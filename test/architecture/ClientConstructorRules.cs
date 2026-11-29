// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// A creation in the constructor of the client that is tolerated for now.
/// </summary>
/// <param name="Type">The simple name of the type that the constructor creates.</param>
/// <param name="Reason">Why the creation belongs to the client and is not behind a seam today.</param>
internal sealed record ClientConstructorAllowance(string Type, string Reason);

/// <summary>
/// The rule that the constructor of the client does not create the services that it is given: a type that the constructor takes as a parameter, and every implementation of a contract that it takes, comes from the container, so that
/// a host can replace it with a verb.
/// </summary>
/// <remarks>
/// <para>
/// The services that the client must not create are derived from the sources and not listed: the types that the constructors of <c>NetTillerClient</c> take as parameters (a type argument of a wrapper counts, so
/// <c>IEnumerable&lt;IConnectionGuard&gt;</c> names <c>IConnectionGuard</c>), when a source declares them, and every type that a source declares as an implementation or a descendant of one of them, found by the base lists of the
/// declarations by simple name and followed until no more are found. The rule then reads every constructor of the client, in every part of the partial class, with its initializer that chains to another constructor, and fails on each
/// creation of one of those types: <c>new T(</c>, a qualified name, and a target-typed <c>new(...)</c> whose type the syntax gives (the declared type of a local, or of a field or property of the client that it is assigned to). A creation
/// inside a lambda in the constructor counts, because it runs on behalf of the client.
/// </para>
/// <para>
/// What the rule does not do: it does not follow the helper methods that the constructor calls, so a forbidden service that a helper creates (a fallback that the constructor asks a method for) is not a finding. The objects that the
/// client builds for its own machinery and that no parameter names (its connection resolver, guard chain, operation pipeline, session pool, the telemetry of the pool, its own telemetry filter and the file sink that a helper
/// creates when no sink was given) are not behind a seam today: they are listed as allowances, each with its reason, so that a passing rule is not read as "the client creates no service that a seam could hold". An allowance is needed
/// while the constructor creates the type, or while a method of the client that the constructor calls by name (one level, <c>Name(...)</c> or <c>this.Name(...)</c>) does; an allowance that nothing needs any more is itself a finding,
/// so the list can only shrink as the creations move behind a seam.
/// </para>
/// </remarks>
internal static class ClientConstructorRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "client-constructor";

	/// <summary>
	/// The simple name of the client class.
	/// </summary>
	public const string CLIENT_TYPE = "NetTillerClient";

	/// <summary>
	/// The folder that the rule scans.
	/// </summary>
	public const string SCAN_ROOT = "src/nettiller/Core";

	/// <summary>
	/// Gets the creations that are tolerated, by the name of the type, each with its reason.
	/// </summary>
	public static ImmutableArray<ClientConstructorAllowance> Allowances { get; } =
	[
		new("ConnectionGuardChain", "The client puts the connection guards that the container registered into one chain that it owns and runs before each connection; the chain is not an item of a seam, so a host cannot replace it."),
		new("DeviceConnectionResolver", "The client builds the resolver that turns a target into a connection from the options, the registry and the services that it is given; no seam holds the resolver today, so a host cannot replace it."),
		new("FileSessionTranscriptSink", "CreateTranscriptSink, which the constructor calls when the container registered no sink, builds the file sink from the options; that fallback is not behind a seam, so a host can only replace it by registering a sink."),
		new("OperationPipeline", "The client builds the pipeline that runs the operation filters from the filters that the container registered; the pipeline itself is not an item of a seam."),
		new("SessionPool", "The client builds the session pool when the options enable it; the pool is not behind a seam today, so a host cannot replace it."),
		new("SessionPoolTelemetry", "The client wraps its pool in the telemetry of the pool; the wrapper belongs to the pool and has no seam of its own."),
		new("TelemetryOperationFilter", "The client puts the filter of its own telemetry in front of the filters that the container registered: it is part of the client, not an item of the seam of operation filters, so a host cannot and need not replace it."),
	];

	/// <summary>
	/// Derives the types that the constructor of the client must not create.
	/// </summary>
	/// <param name="files">The parsed sources of the core.</param>
	/// <returns>The simple names of the declared types that a constructor of the client takes as parameters, and of every declared type that implements or derives from one of them.</returns>
	public static FrozenSet<string> ForbiddenTypes(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		CSharpSourceFile[] sources = [.. files];
		Dictionary<string, HashSet<string>> bases = new(StringComparer.Ordinal);

		foreach (BaseTypeDeclarationSyntax declaration in sources.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>()))
		{
			if (!bases.TryGetValue(declaration.Identifier.ValueText, out HashSet<string>? names))
			{
				names = new HashSet<string>(StringComparer.Ordinal);
				bases[declaration.Identifier.ValueText] = names;
			}

			names.UnionWith(declaration.BaseList?.Types.SelectMany(static type => type.Type.DescendantNodesAndSelf().OfType<SimpleNameSyntax>()).Select(static name => name.Identifier.ValueText) ?? []);
		}

		HashSet<string> forbidden = new(
			Constructors(sources)
				.SelectMany(static constructor => constructor.Constructor.ParameterList.Parameters)
				.Where(static parameter => parameter.Type is not null)
				.SelectMany(static parameter => parameter.Type!.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
				.Select(static name => name.Identifier.ValueText)
				.Where(bases.ContainsKey),
			StringComparer.Ordinal);

		bool changed = true;

		while (changed)
		{
			changed = false;

			foreach ((string name, HashSet<string> parents) in bases)
			{
				if (!forbidden.Contains(name) && parents.Overlaps(forbidden))
				{
					forbidden.Add(name);
					changed = true;
				}
			}
		}

		return forbidden.ToFrozenSet(StringComparer.Ordinal);
	}

	/// <summary>
	/// Checks the constructors of the client.
	/// </summary>
	/// <param name="files">The parsed sources of the core.</param>
	/// <param name="allowances">The tolerated creations, from <see cref="Allowances"/>.</param>
	/// <returns>One finding per creation by a constructor of a type from <see cref="ForbiddenTypes"/> that is not allowed, one per allowance that no creation of a constructor or of a method that it calls needs, and one when no constructor of the client is found.</returns>
	public static IReadOnlyList<SourceViolation> Check(IEnumerable<CSharpSourceFile> files, IReadOnlyCollection<ClientConstructorAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(allowances);

		CSharpSourceFile[] sources = [.. files.OrderBy(static file => file.RelativePath, StringComparer.Ordinal)];
		List<(CSharpSourceFile File, ConstructorDeclarationSyntax Constructor)> constructors = [.. Constructors(sources)];

		if (constructors.Count == 0)
		{
			return [new SourceViolation(SCAN_ROOT, 0, RULE, $"The constructor of {CLIENT_TYPE} was not found in the sources: the rule cannot judge it.")];
		}

		FrozenSet<string> forbidden = ForbiddenTypes(sources);
		Dictionary<string, string> memberTypes = MemberTypes(sources);
		HashSet<string> allowed = new(allowances.Select(static allowance => allowance.Type), StringComparer.Ordinal);
		HashSet<string> used = new(StringComparer.Ordinal);
		List<SourceViolation> violations = [];

		foreach ((CSharpSourceFile file, ConstructorDeclarationSyntax constructor) in constructors)
		{
			foreach (BaseObjectCreationExpressionSyntax creation in constructor.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
			{
				string? type = CreatedTypeOf(creation, memberTypes);

				if (type is null)
				{
					continue;
				}

				if (allowed.Contains(type))
				{
					used.Add(type);
				}
				else if (forbidden.Contains(type))
				{
					violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(creation), RULE, $"The constructor of {CLIENT_TYPE} creates '{type}', a service that it is given or an implementation of one: take it from the container, so that a host can replace it."));
				}
			}
		}

		// A creation in a method of the client that a constructor calls by name keeps an allowance needed; it is never a finding, because the rule does not follow helpers.
		HashSet<string> called = new(constructors.SelectMany(static pair => pair.Constructor.DescendantNodes().OfType<InvocationExpressionSyntax>()).Select(CalledMethodName).OfType<string>(), StringComparer.Ordinal);

		foreach (MethodDeclarationSyntax helper in Helpers(sources).Where(helper => called.Contains(helper.Identifier.ValueText)))
		{
			used.UnionWith(helper.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>().Select(creation => CreatedTypeOf(creation, memberTypes)).OfType<string>());
		}

		foreach (ClientConstructorAllowance allowance in allowances.Where(allowance => !used.Contains(allowance.Type)))
		{
			violations.Add(new SourceViolation(SCAN_ROOT, 0, RULE, $"The allowance for '{allowance.Type}' is not needed any more: the constructor of {CLIENT_TYPE} does not create it; delete the entry."));
		}

		return violations;
	}

	private static IEnumerable<(CSharpSourceFile File, ConstructorDeclarationSyntax Constructor)> Constructors(IEnumerable<CSharpSourceFile> files) =>
		files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes()
			.OfType<ClassDeclarationSyntax>()
			.Where(static declaration => declaration.Identifier.ValueText == CLIENT_TYPE)
			.SelectMany(static declaration => declaration.Members.OfType<ConstructorDeclarationSyntax>())
			.Where(static constructor => !constructor.Modifiers.Any(SyntaxKind.StaticKeyword))
			.Select(constructor => (file, constructor)));

	private static IEnumerable<MethodDeclarationSyntax> Helpers(IEnumerable<CSharpSourceFile> files) =>
		files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes()
			.OfType<ClassDeclarationSyntax>()
			.Where(static declaration => declaration.Identifier.ValueText == CLIENT_TYPE)
			.SelectMany(static declaration => declaration.Members.OfType<MethodDeclarationSyntax>()));

	// The name of the method that a call names when the call is a plain name or goes through this; a call on another receiver is not a method of the client.
	private static string? CalledMethodName(InvocationExpressionSyntax call) => call.Expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access => access.Name.Identifier.ValueText,
		_ => null,
	};

	private static string? CreatedTypeOf(BaseObjectCreationExpressionSyntax creation, Dictionary<string, string> memberTypes) => creation switch
	{
		ObjectCreationExpressionSyntax explicitCreation => SimpleNameOf(explicitCreation.Type),
		ImplicitObjectCreationExpressionSyntax implicitCreation => TargetTypeOf(implicitCreation, memberTypes),
		_ => null,
	};

	// The declared types of the fields and properties of the client, by name, for the creations that are target-typed by an assignment.
	private static Dictionary<string, string> MemberTypes(IEnumerable<CSharpSourceFile> files)
	{
		Dictionary<string, string> types = new(StringComparer.Ordinal);

		foreach (ClassDeclarationSyntax client in files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()).Where(static declaration => declaration.Identifier.ValueText == CLIENT_TYPE))
		{
			foreach (FieldDeclarationSyntax field in client.Members.OfType<FieldDeclarationSyntax>().Where(static field => SimpleNameOf(field.Declaration.Type) is not null))
			{
				foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
				{
					types.TryAdd(variable.Identifier.ValueText, SimpleNameOf(field.Declaration.Type)!);
				}
			}

			foreach (PropertyDeclarationSyntax property in client.Members.OfType<PropertyDeclarationSyntax>().Where(static property => SimpleNameOf(property.Type) is not null))
			{
				types.TryAdd(property.Identifier.ValueText, SimpleNameOf(property.Type)!);
			}
		}

		return types;
	}

	private static string? TargetTypeOf(ImplicitObjectCreationExpressionSyntax creation, Dictionary<string, string> memberTypes) => creation.Parent switch
	{
		EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } } => SimpleNameOf(declaration.Type),
		AssignmentExpressionSyntax assignment when assignment.Right == creation && NameOf(assignment.Left) is { } name && memberTypes.TryGetValue(name, out string? type) => type,
		_ => null,
	};

	private static string? NameOf(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		_ => null,
	};

	private static string? SimpleNameOf(TypeSyntax type) => type switch
	{
		IdentifierNameSyntax identifier when identifier.Identifier.ValueText != "var" => identifier.Identifier.ValueText,
		GenericNameSyntax generic => generic.Identifier.ValueText,
		QualifiedNameSyntax qualified => SimpleNameOf(qualified.Right),
		AliasQualifiedNameSyntax alias => SimpleNameOf(alias.Name),
		NullableTypeSyntax nullable => SimpleNameOf(nullable.ElementType),
		_ => null,
	};
}
