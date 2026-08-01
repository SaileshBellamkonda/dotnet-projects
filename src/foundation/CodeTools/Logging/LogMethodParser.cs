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
internal sealed class LogMethodParser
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

	private AttributeSettings ReadAttribute(AttributeData attribute)
	{
		AttributeSettings settings = new();
		IMethodSymbol constructor = attribute.AttributeConstructor!;

		ImmutableArrayHelper.ForEach(attribute.ConstructorArguments, (argument, index) =>
		{
			ITypeSymbol parameterType = constructor.Parameters[index].Type;

			if (SymbolEqualityComparer.Default.Equals(parameterType, _symbols.LogLevel))
			{
				settings.Level = Convert.ToInt32(argument.Value, CultureInfo.InvariantCulture);
			}
			else if (parameterType.SpecialType == SpecialType.System_Int32)
			{
				settings.EventId = Convert.ToInt32(argument.Value, CultureInfo.InvariantCulture);
				settings.EventIdIsExplicit = true;
			}
			else if (parameterType.SpecialType == SpecialType.System_String && argument.Value is string message)
			{
				settings.Message = message;
				settings.MessageProvided = true;
			}
		});

		foreach (KeyValuePair<string, TypedConstant> named in attribute.NamedArguments)
		{
			TypedConstant value = named.Value;

			switch (named.Key)
			{
				case "EventId":
					settings.EventId = Convert.ToInt32(value.Value, CultureInfo.InvariantCulture);
					settings.EventIdIsExplicit = true;
					break;
				case "EventName":
					settings.EventName = value.Value as string;
					break;
				case "Level":
					settings.Level = Convert.ToInt32(value.Value, CultureInfo.InvariantCulture);
					break;
				case "Message":
					if (value.Value is string namedMessage)
					{
						settings.Message = namedMessage;
						settings.MessageProvided = true;
					}

					break;
				case "SkipEnabledCheck":
					settings.SkipEnabledCheck = value.Value is true;
					break;
				case "ResourceKey":
					settings.ResourceKey = value.Value as string;
					break;
				default:
					break;
			}
		}

		return settings;
	}

	private bool ReadParameters(IMethodSymbol method, MethodDeclarationSyntax syntax, out List<LogParameterSpec> parameters, out bool isExtension)
	{
		parameters = [];
		isExtension = false;
		bool ok = true;
		bool loggerFound = false;
		bool exceptionFound = false;
		bool cultureFound = false;
		bool providerFound = false;
		bool levelFound = false;

		for (int i = 0; i < method.Parameters.Length; i++)
		{
			IParameterSymbol symbol = method.Parameters[i];
			ParameterSyntax? parameterSyntax = syntax.ParameterList.Parameters[i];
			Location location = symbol.Locations.FirstOrDefault() ?? Location.None;
			SyntaxTokenList modifiers = parameterSyntax.Modifiers;

			if (i == 0 && modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ThisKeyword)))
			{
				isExtension = true;
			}

			bool isIn = modifiers.Any(modifier => modifier.IsKind(SyntaxKind.InKeyword));
			bool isRefReadonly = modifiers.Any(modifier => modifier.IsKind(SyntaxKind.RefKeyword)) && modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ReadOnlyKeyword));
			bool isRef = symbol.RefKind == RefKind.Ref && !isRefReadonly;
			bool unsupported = symbol.RefKind == RefKind.Out
				|| modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ParamsKeyword))
				|| symbol.ScopedKind != ScopedKind.None
				|| symbol.Type.IsRefLikeType
				|| CannotBeBoxed(symbol.Type);

			if (unsupported)
			{
				Report(DiagnosticDescriptors.UnsupportedParameter, location, method.Name, symbol.Name);
				ok = false;
				continue;
			}

			if (symbol.Name.StartsWith("_", StringComparison.Ordinal))
			{
				Report(DiagnosticDescriptors.InvalidParameterName, location, method.Name, symbol.Name);
				ok = false;
				continue;
			}

			ParameterKind kind = ParameterKind.Template;

			if (!loggerFound && _symbols.IsLogger(symbol.Type))
			{
				kind = ParameterKind.Logger;
				loggerFound = true;
			}
			else if (!providerFound && _symbols.IsRedactorProvider(symbol.Type))
			{
				kind = ParameterKind.RedactorProvider;
				providerFound = true;
			}
			else if (!exceptionFound && _symbols.IsException(symbol.Type))
			{
				kind = ParameterKind.Exception;
				exceptionFound = true;
			}
			else if (!levelFound && SymbolEqualityComparer.Default.Equals(symbol.Type, _symbols.LogLevel))
			{
				kind = ParameterKind.LogLevel;
				levelFound = true;
			}
			else if (!cultureFound && SymbolEqualityComparer.Default.Equals(symbol.Type, _symbols.CultureInfo))
			{
				kind = ParameterKind.Culture;
				cultureFound = true;
			}

			ClassificationSpec? classification = ReadClassification(method, symbol, kind, location, ref ok);
			string qualifier = isRefReadonly ? "ref readonly " : isRef ? "ref " : isIn ? "in " : string.Empty;

			parameters.Add(new LogParameterSpec(
				symbol.Name,
				SyntaxFacts.GetKeywordKind(symbol.Name) != SyntaxKind.None ? "@" + symbol.Name : symbol.Name,
				symbol.Type.ToDisplayString(_typeFormat),
				qualifier,
				kind,
				_symbols.IsEnumerable(symbol.Type),
				GetNullKind(symbol.Type),
				classification,
				LacksUsefulToString(symbol.Type),
				LocationInfo.From(location)));
		}

		return ok;
	}

	private ClassificationSpec? ReadClassification(IMethodSymbol method, IParameterSymbol parameter, ParameterKind kind, Location location, ref bool ok)
	{
		if (_symbols.DataClassificationAttribute is null)
		{
			return null;
		}

		List<AttributeData> classifications = [.. parameter.GetAttributes().Where(data => data.AttributeClass is not null && _symbols.IsClassificationAttribute(data.AttributeClass))];

		if (classifications.Count == 0)
		{
			return null;
		}

		if (classifications.Count > 1)
		{
			Report(DiagnosticDescriptors.UnsupportedClassificationAttribute, location, method.Name, parameter.Name, "more than one classification attribute is applied");
			ok = false;
			return null;
		}

		if (kind != ParameterKind.Template || _symbols.IsEnumerable(parameter.Type))
		{
			string description = kind != ParameterKind.Template ? DescribeKind(kind) : "collection";
			Report(DiagnosticDescriptors.UnsupportedClassifiedParameter, location, method.Name, parameter.Name, description);
			ok = false;
			return null;
		}

		AttributeData data = classifications[0];

		if (data.NamedArguments.Length > 0)
		{
			Report(DiagnosticDescriptors.UnsupportedClassificationAttribute, location, method.Name, parameter.Name, "named arguments are not supported");
			ok = false;
			return null;
		}

		List<string> arguments = [];

		foreach (TypedConstant argument in data.ConstructorArguments)
		{
			string? literal = RenderConstant(argument);

			if (literal is null)
			{
				Report(DiagnosticDescriptors.UnsupportedClassificationAttribute, location, method.Name, parameter.Name, "a constructor argument is not a simple constant");
				ok = false;
				return null;
			}

			arguments.Add(literal);
		}

		return new ClassificationSpec(data.AttributeClass!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), string.Join(", ", arguments));
	}

	private static string? RenderConstant(TypedConstant constant)
	{
		if (constant.Kind == TypedConstantKind.Primitive)
		{
			return constant.Value switch
			{
				null => "null",
				string text => SymbolDisplay.FormatLiteral(text, quote: true),
				bool flag => flag ? "true" : "false",
				char character => SymbolDisplay.FormatLiteral(character, quote: true),

				// A fractional constant must keep its type: 2.5 does not convert to float, and the default text of a double may drop digits.
				float single => float.IsNaN(single) || float.IsInfinity(single) ? null : single.ToString("G9", CultureInfo.InvariantCulture) + "F",
				double number => double.IsNaN(number) || double.IsInfinity(number) ? null : number.ToString("G17", CultureInfo.InvariantCulture),
				IFormattable number => Convert.ToString(number, CultureInfo.InvariantCulture),
				_ => null,
			};
		}

		if (constant.Kind == TypedConstantKind.Enum && constant.Type is not null)
		{
			string type = constant.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

			return $"({type}){Convert.ToString(constant.Value, CultureInfo.InvariantCulture)}";
		}

		return null;
	}

	private string? ResolveLogger(IMethodSymbol method, ContainerSpec container, List<LogParameterSpec> parameters, Location location, out bool isParameter)
	{
		LogParameterSpec? parameter = parameters.FirstOrDefault(candidate => candidate.Kind == ParameterKind.Logger);

		if (parameter is not null)
		{
			isParameter = true;
			return parameter.CodeName;
		}

		isParameter = false;

		if (method.IsStatic)
		{
			Report(DiagnosticDescriptors.MissingLogger, location, method.Name);
			return null;
		}

		List<string> members = FindMembers(method, location, _symbols.IsLogger);

		if (members.Count == 0)
		{
			Report(DiagnosticDescriptors.MissingLogger, location, method.Name);
			return null;
		}

		if (members.Count > 1)
		{
			Report(DiagnosticDescriptors.MultipleLoggers, location, method.Name, container.DisplayName);
			return null;
		}

		return members[0];
	}

	/// <summary>
	/// Finds the redactor provider the classified parameters are redacted with. A provider that is needed and cannot be chosen
	/// is reported, and <paramref name="failed"/> is set, because the method cannot be written without one.
	/// </summary>
	/// <param name="method">The logging method.</param>
	/// <param name="container">The declaring type, for messages.</param>
	/// <param name="parameters">The parameters of the method.</param>
	/// <param name="location">Where to report.</param>
	/// <param name="failed"><see langword="true"/> when a provider is needed and none could be chosen.</param>
	/// <returns>The expression that reads the provider, or <see langword="null"/> when none is needed or none could be chosen.</returns>
	private string? ResolveProvider(IMethodSymbol method, ContainerSpec container, List<LogParameterSpec> parameters, Location location, out bool failed)
	{
		failed = false;

		if (!parameters.Any(parameter => parameter.Classification is not null))
		{
			return null;
		}

		LogParameterSpec? parameter = parameters.FirstOrDefault(candidate => candidate.Kind == ParameterKind.RedactorProvider);

		if (parameter is not null)
		{
			return parameter.CodeName;
		}

		string firstClassified = parameters.First(candidate => candidate.Classification is not null).Name;

		failed = true;

		if (method.IsStatic)
		{
			Report(DiagnosticDescriptors.MissingRedactorProvider, location, method.Name, firstClassified);
			return null;
		}

		List<string> members = FindMembers(method, location, _symbols.IsRedactorProvider);

		if (members.Count == 0)
		{
			Report(DiagnosticDescriptors.MissingRedactorProvider, location, method.Name, firstClassified);
			return null;
		}

		if (members.Count > 1)
		{
			Report(DiagnosticDescriptors.MultipleRedactorProviders, location, method.Name, container.DisplayName);
			return null;
		}

		failed = false;

		return members[0];
	}

	/// <summary>
	/// Finds the instance fields, and the parameters of the primary constructor, whose type matches. Fields win over
	/// primary-constructor parameters; base classes contribute only fields that are not private. A primary constructor parameter
	/// that a member of another type, or a parameter of the logging method, hides is left out and reported, because the name would
	/// bind to the hiding one in the generated method.
	/// </summary>
	private List<string> FindMembers(IMethodSymbol method, Location location, Func<ITypeSymbol, bool> matches)
	{
		INamedTypeSymbol type = method.ContainingType;
		List<string> fields = [];

		for (INamedTypeSymbol? current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
		{
			foreach (IFieldSymbol field in current.GetMembers().OfType<IFieldSymbol>())
			{
				if (field.IsStatic || field.IsImplicitlyDeclared || !matches(field.Type))
				{
					continue;
				}

				if (SymbolEqualityComparer.Default.Equals(current, type) || field.DeclaredAccessibility != Accessibility.Private)
				{
					fields.Add("this." + field.Name);
				}
			}
		}

		if (fields.Count > 0)
		{
			return fields;
		}

		// A primary constructor has no ConstructorDeclarationSyntax: its declaring syntax is the type declaration itself.
		IMethodSymbol? primary = type.InstanceConstructors.FirstOrDefault(constructor => constructor.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is TypeDeclarationSyntax));

		List<string> usable = [];

		foreach (IParameterSymbol parameter in primary?.Parameters.Where(candidate => matches(candidate.Type)) ?? [])
		{
			if (IsHidden(method, parameter.Name, matches))
			{
				Report(DiagnosticDescriptors.PrimaryConstructorParameterHidden, location, method.Name, parameter.Name);
			}
			else
			{
				usable.Add(parameter.Name);
			}
		}

		return usable;
	}

	/// <summary>
	/// Reports whether a name that reads a primary constructor parameter would bind to something else inside the logging method: a
	/// parameter of the method, or a member of the type (or a non-private member of a base type) whose type does not match. A
	/// member of a matching type is no obstacle: it is what a record's positional parameter turns into, and it reads the same logger.
	/// </summary>
	private static bool IsHidden(IMethodSymbol method, string name, Func<ITypeSymbol, bool> matches)
	{
		if (method.Parameters.Any(parameter => string.Equals(parameter.Name, name, StringComparison.Ordinal)))
		{
			return true;
		}

		for (INamedTypeSymbol? current = method.ContainingType; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
		{
			foreach (ISymbol member in current.GetMembers(name))
			{
				if (member.IsImplicitlyDeclared
					|| (!SymbolEqualityComparer.Default.Equals(current, method.ContainingType) && member.DeclaredAccessibility == Accessibility.Private))
				{
					continue;
				}

				ITypeSymbol? memberType = member switch
				{
					IFieldSymbol field => field.Type,
					IPropertySymbol property => property.Type,
					_ => null,
				};

				if (memberType is null || !matches(memberType))
				{
					return true;
				}
			}
		}

		return false;
	}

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

	private sealed class AttributeSettings
	{
		public int EventId { get; set; } = -1;

		public bool EventIdIsExplicit { get; set; }

		public string? EventName { get; set; }

		public int? Level { get; set; }

		public string Message { get; set; } = string.Empty;

		/// <summary>Gets or sets a value indicating whether the attribute sets a message (an empty one counts); without one the text comes from a resx file.</summary>
		public bool MessageProvided { get; set; }

		public bool SkipEnabledCheck { get; set; }

		public string? ResourceKey { get; set; }
	}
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
