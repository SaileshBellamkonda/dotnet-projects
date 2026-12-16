// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Reads a <c>[LocalizedLoggerMessage]</c> method into a <see cref="LogMethodSpec"/> and reports everything wrong with it.
/// </summary>
internal sealed partial class LogMethodParser
{
	private static readonly SymbolDisplayFormat _typeFormat = SymbolDisplayFormat.FullyQualifiedFormat
		.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

	/// <summary>
	/// The oldest C# language version the generated code compiles with.
	/// </summary>
	private const LanguageVersion MINIMUM_LANGUAGE_VERSION = LanguageVersion.CSharp9;

	private readonly KnownSymbols _symbols;
	private readonly List<DiagnosticInfo> _diagnostics = [];

	public LogMethodParser(KnownSymbols symbols)
	{
		_symbols = symbols;
	}

	/// <summary>
	/// Reads one attributed method.
	/// </summary>
	/// <param name="context">The syntax and semantic context of the method.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The spec, or <see langword="null"/> in <see cref="LogMethodParseResult.Spec"/> when the method cannot be generated.</returns>
	public static LogMethodParseResult Parse(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
	{
		if (context.TargetSymbol is not IMethodSymbol method || context.TargetNode is not MethodDeclarationSyntax syntax)
		{
			return new LogMethodParseResult(null, EquatableArray<DiagnosticInfo>.Empty);
		}

		SymbolLookup lookup = KnownSymbols.Lookup(context.SemanticModel.Compilation);

		if (lookup.Symbols is null)
		{
			return new LogMethodParseResult(null, new EquatableArray<DiagnosticInfo>([DiagnosticInfo.Create(DiagnosticDescriptors.MissingRequiredType, syntax.Identifier.GetLocation(), method.Name, lookup.MissingType!)]));
		}

		if (lookup.LanguageVersion < MINIMUM_LANGUAGE_VERSION)
		{
			return new LogMethodParseResult(
				null,
				new EquatableArray<DiagnosticInfo>([DiagnosticInfo.Create(DiagnosticDescriptors.LanguageVersionTooLow, syntax.Identifier.GetLocation(), method.Name, LanguageVersionFacts.ToDisplayString(MINIMUM_LANGUAGE_VERSION), LanguageVersionFacts.ToDisplayString(lookup.LanguageVersion))]));
		}

		LogMethodParser parser = new(lookup.Symbols);
		LogMethodSpec? spec = parser.ParseMethod(method, syntax, context.Attributes[0], cancellationToken);

		return new LogMethodParseResult(spec, new EquatableArray<DiagnosticInfo>(parser._diagnostics));
	}

	private LogMethodSpec? ParseMethod(IMethodSymbol method, MethodDeclarationSyntax syntax, AttributeData attribute, CancellationToken cancellationToken)
	{
		Location methodLocation = syntax.Identifier.GetLocation();
		string methodName = method.Name;
		bool valid = true;

		// Source that does not compile is left to the compiler, which already says what is wrong: a parameter without a name, a parameter or
		// return type that does not resolve, and an attribute whose arguments do not bind. Reporting on top of that only adds noise while
		// somebody is typing.
		if (method.Parameters.Any(parameter => parameter.Name.Length == 0 || parameter.Type.TypeKind == TypeKind.Error)
			|| method.ReturnType.TypeKind == TypeKind.Error
			|| HasUnboundArguments(attribute))
		{
			return null;
		}

		if (methodName.StartsWith("_", StringComparison.Ordinal))
		{
			Report(DiagnosticDescriptors.InvalidMethodName, methodLocation, methodName);
			valid = false;
		}

		if (!syntax.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PartialKeyword)))
		{
			Report(DiagnosticDescriptors.NotPartial, methodLocation, methodName);
			valid = false;
		}
		else if (syntax.Body is not null || syntax.ExpressionBody is not null)
		{
			Report(DiagnosticDescriptors.HasBody, methodLocation, methodName);
			valid = false;
		}

		if (!method.ReturnsVoid)
		{
			Report(DiagnosticDescriptors.NotVoid, methodLocation, methodName);
			valid = false;
		}

		if (method.IsGenericMethod)
		{
			Report(DiagnosticDescriptors.GenericMethod, methodLocation, methodName);
			valid = false;
		}

		ContainerSpec? container = ReadContainer(method, syntax, methodLocation);

		if (container is null)
		{
			return null;
		}

		AttributeSettings settings = ReadAttribute(attribute);

		if (!_symbols.HasInterpolatedStringHandler)
		{
			Report(DiagnosticDescriptors.MissingInterpolatedStringHandler, methodLocation, methodName);
			valid = false;
		}

		if (!ReadParameters(method, syntax, out List<LogParameterSpec> parameters, out bool isExtension))
		{
			valid = false;
		}

		Location attributeLocation = attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation() ?? methodLocation;

		if (!MessageTemplate.TryParse(settings.Message, out MessageTemplate template, out string templateError))
		{
			Report(DiagnosticDescriptors.MalformedTemplate, attributeLocation, methodName, templateError);
			valid = false;
		}

		if (!valid)
		{
			return null;
		}

		string? loggerExpression = ResolveLogger(method, container, parameters, methodLocation, out bool loggerIsParameter);
		string? providerExpression = ResolveProvider(method, container, parameters, methodLocation, out bool providerFailed);

		// Both are resolved before giving up, so a method with no logger and no provider reports both.
		if (loggerExpression is null || providerFailed)
		{
			return null;
		}

		// A LogLevel parameter supplies the level only when the attribute does not.
		string? levelParameter = null;

		if (settings.Level is null)
		{
			LogParameterSpec? levelSpec = parameters.FirstOrDefault(parameter => parameter.Kind == ParameterKind.LogLevel);

			if (levelSpec is null)
			{
				Report(DiagnosticDescriptors.MissingLevel, methodLocation, methodName);
				return null;
			}

			levelParameter = levelSpec.CodeName;
		}
		else
		{
			parameters = [.. parameters.Select(parameter => parameter.Kind == ParameterKind.LogLevel ? parameter with { Kind = ParameterKind.Template } : parameter)];
		}

		// Read before the template can turn the exception into an ordinary argument: an exception the message names is rendered in
		// the text and is still the exception of the entry, which is what the sinks that record exceptions look at.
		LogParameterSpec? exception = parameters.FirstOrDefault(parameter => parameter.Kind == ParameterKind.Exception);

		if (!ClassifySpecialParameters(methodName, template, settings.Message, parameters, methodLocation, out parameters))
		{
			return null;
		}

		if (!CheckPlaceholders(methodName, template, settings.Message, parameters, attributeLocation, methodLocation))
		{
			return null;
		}

		int eventId = settings.EventIdIsExplicit
			? settings.EventId
			: ComputeEventId(string.IsNullOrWhiteSpace(settings.EventName) ? methodName : settings.EventName!);

		string resourceKey = string.IsNullOrWhiteSpace(settings.ResourceKey)
			? $"{container.TypeChain}.{methodName}"
			: settings.ResourceKey!;

		LogParameterSpec? culture = parameters.FirstOrDefault(parameter => parameter.Kind == ParameterKind.Culture);

		return new LogMethodSpec(
			container,
			methodName,
			string.Join(" ", syntax.Modifiers.Select(modifier => modifier.Text)),
			isExtension,
			loggerExpression,
			providerExpression,
			settings.Level,
			levelParameter,
			eventId,
			settings.EventIdIsExplicit,
			string.IsNullOrWhiteSpace(settings.EventName) ? null : settings.EventName,
			settings.SkipEnabledCheck,
			settings.Message,
			!settings.MessageProvided,
			template,
			resourceKey,
			exception?.CodeName,
			culture?.CodeName,
			new EquatableArray<LogParameterSpec>(parameters),
			LocationInfo.From(methodLocation),
			LocationInfo.From(attributeLocation),
			syntax.GetLeadingTrivia().Any(trivia => trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia)));
	}

	private ContainerSpec? ReadContainer(IMethodSymbol method, MethodDeclarationSyntax syntax, Location methodLocation)
	{
		List<TypeNode> nodes = [];
		SyntaxNode? parent = syntax.Parent;

		while (parent is TypeDeclarationSyntax declaration)
		{
			string? keyword = GetKeyword(declaration);

			// A file-local type is private to its file, so a part written into the generated file would be another type.
			if (keyword is null
				|| !declaration.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PartialKeyword))
				|| declaration.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.FileKeyword)))
			{
				Report(DiagnosticDescriptors.ContainingTypeNotSupported, methodLocation, method.Name, method.ContainingType.Name);
				return null;
			}

			parent = parent.Parent;
		}

		if (syntax.Parent is not TypeDeclarationSyntax)
		{
			Report(DiagnosticDescriptors.ContainingTypeNotSupported, methodLocation, method.Name, method.ContainingType.Name);
			return null;
		}

		Stack<INamedTypeSymbol> chain = new();

		for (INamedTypeSymbol? current = method.ContainingType; current is not null; current = current.ContainingType)
		{
			chain.Push(current);
		}

		foreach (INamedTypeSymbol type in chain)
		{
			TypeDeclarationSyntax? declaration = type.DeclaringSyntaxReferences
				.Select(reference => reference.GetSyntax())
				.OfType<TypeDeclarationSyntax>()
				.FirstOrDefault();

			string? keyword = declaration is null ? null : GetKeyword(declaration);

			if (keyword is null)
			{
				Report(DiagnosticDescriptors.ContainingTypeNotSupported, methodLocation, method.Name, method.ContainingType.Name);
				return null;
			}

			string name = type.TypeParameters.Length == 0
				? type.Name
				: $"{type.Name}<{string.Join(", ", type.TypeParameters.Select(parameter => parameter.Name))}>";

			nodes.Add(new TypeNode(keyword, name));
		}

		string metadataKey = string.Join("+", chain.Select(type => type.MetadataName));
		string ns = method.ContainingType.ContainingNamespace is { IsGlobalNamespace: false } containing
			? containing.ToDisplayString()
			: string.Empty;

		if (ns.Length > 0)
		{
			metadataKey = $"{ns}.{metadataKey}";
		}

		return new ContainerSpec(ns, new EquatableArray<TypeNode>(nodes), metadataKey);
	}

	private static string? GetKeyword(TypeDeclarationSyntax declaration)
	{
		if (declaration.IsKind(SyntaxKind.ClassDeclaration))
		{
			return "class";
		}

		if (declaration.IsKind(SyntaxKind.StructDeclaration))
		{
			return "struct";
		}

		if (declaration is RecordDeclarationSyntax record)
		{
			return record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) ? "record struct" : "record";
		}

		return null;
	}

	/// <summary>
	/// Reports whether the compiler could not bind the attribute: no constructor fits, or an argument is an error constant such as
	/// <c>LogLevel.Typo</c> or a string where a level belongs.
	/// </summary>
	private static bool HasUnboundArguments(AttributeData attribute)
		=> attribute.AttributeConstructor is null
			|| attribute.ConstructorArguments.Any(argument => argument.Kind == TypedConstantKind.Error)
			|| attribute.NamedArguments.Any(named => named.Value.Kind == TypedConstantKind.Error);

	private bool ClassifySpecialParameters(string methodName, MessageTemplate template, string message, List<LogParameterSpec> parameters, Location location, out List<LogParameterSpec> updated)
		=> TemplateBinder.ClassifySpecialParameters(methodName, template, message, parameters, LocationInfo.From(location), _diagnostics, out updated);

	private bool CheckPlaceholders(string methodName, MessageTemplate template, string message, List<LogParameterSpec> parameters, Location templateLocation, Location methodLocation)
		=> TemplateBinder.CheckPlaceholders(methodName, template, message, parameters, LocationInfo.From(templateLocation), LocationInfo.From(methodLocation), _diagnostics);

	internal static bool Matches(TemplateHole hole, LogParameterSpec parameter) => TemplateBinder.Matches(hole, parameter);

	internal static bool Matches(string holeName, LogParameterSpec parameter) => TemplateBinder.Matches(holeName, parameter);

	private static string DescribeKind(ParameterKind kind) => TemplateBinder.DescribeKind(kind);

	/// <summary>
	/// Reports whether rendering a value of the type shows its type name: no class of its hierarchy overrides <c>ToString</c> (a record
	/// does, with the compiler's own), it is neither formattable, convertible nor enumerable, and it is not an enum. A type whose
	/// runtime type is unknown (an interface, <see cref="object"/>, a type parameter) counts as fine, because the value may well
	/// override it. Types that make sense of <c>ToString</c> are far more common than the ones that do not, so a doubt is never a warning.
	/// </summary>
	private bool LacksUsefulToString(ITypeSymbol type)
	{
		if (type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T && type is INamedTypeSymbol nullable)
		{
			type = nullable.TypeArguments[0];
		}

		if (type.SpecialType != SpecialType.None
			|| type.TypeKind is TypeKind.Enum or TypeKind.Array or TypeKind.Interface or TypeKind.TypeParameter or TypeKind.Dynamic or TypeKind.Error or TypeKind.Pointer or TypeKind.FunctionPointer
			|| type.IsTupleType
			|| _symbols.IsEnumerable(type)
			|| type.AllInterfaces.Any(contract => contract.ToDisplayString() is "System.IFormattable" or "System.IConvertible"))
		{
			return false;
		}

		for (INamedTypeSymbol? current = type as INamedTypeSymbol; current is not null && current.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType); current = current.BaseType)
		{
			if (current.GetMembers("ToString").OfType<IMethodSymbol>().Any(candidate => candidate.IsOverride && candidate.Parameters.Length == 0))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Reports whether a value of the type cannot be stored in the state as an <see cref="object"/>: a pointer, a function pointer, or an
	/// array of those.
	/// </summary>
	private static bool CannotBeBoxed(ITypeSymbol type)
		=> type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer
			|| (type is IArrayTypeSymbol array && CannotBeBoxed(array.ElementType));

	private static NullKind GetNullKind(ITypeSymbol type)
	{
		if (type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
		{
			return NullKind.NullableValue;
		}

		return type.IsValueType ? NullKind.Never : NullKind.Reference;
	}

	/// <summary>
	/// Computes the id the framework's generator gives a method that sets none: a non-randomized FNV-1a hash of the event name
	/// or the method name, made non-negative.
	/// </summary>
	/// <param name="text">The event name, or the method name when there is none.</param>
	/// <returns>The event id.</returns>
	internal static int ComputeEventId(string text)
	{
		uint hash = 2166136261u;

		foreach (char c in text)
		{
			hash = unchecked((c ^ hash) * 16777619u);
		}

		int signed = unchecked((int)hash);

		return signed == int.MinValue ? 0 : Math.Abs(signed);
	}

	private void Report(DiagnosticDescriptor descriptor, Location location, params string[] arguments)
		=> _diagnostics.Add(DiagnosticInfo.Create(descriptor, location, arguments));
}

/// <summary>
/// Small helpers over <see cref="System.Collections.Immutable.ImmutableArray{T}"/> that keep the parser readable.
/// </summary>
internal static class ImmutableArrayHelper
{
	public static void ForEach<T>(System.Collections.Immutable.ImmutableArray<T> array, Action<T, int> action)
	{
		for (int i = 0; i < array.Length; i++)
		{
			action(array[i], i);
		}
	}
}
