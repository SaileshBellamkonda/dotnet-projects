// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// One feature verb: a public static extension method in a public static class whose first parameter is a feature builder.
/// </summary>
/// <param name="File">The repository-relative path of the file that declares the verb.</param>
/// <param name="Line">The line of the declaration.</param>
/// <param name="Project">The project folder (repository-relative) that owns the file; the unit that the name-clash rule compares.</param>
/// <param name="Name">The method name.</param>
/// <param name="Receiver">The simple name of the receiver type (the type parameter name for a generic receiver).</param>
/// <param name="IsGenericReceiver">Whether the receiver is a method type parameter constrained to a feature builder.</param>
/// <param name="ReturnType">The return type as written.</param>
/// <param name="ParameterTypes">The types of the parameters after the receiver, as written.</param>
/// <param name="Seams">The names of the <c>FeatureSeams</c> constants that the method body refers to.</param>
internal sealed record FeatureVerb(
	string File,
	int Line,
	string Project,
	string Name,
	string Receiver,
	bool IsGenericReceiver,
	string ReturnType,
	ImmutableArray<string> ParameterTypes,
	ImmutableArray<string> Seams);

/// <summary>
/// A verb name that is allowed to break the conventions for now.
/// </summary>
/// <param name="Method">The method name.</param>
/// <param name="Reason">Why the name is tolerated and what removes it.</param>
internal sealed record FeatureVerbAllowance(string Method, string Reason);

/// <summary>
/// The verb-convention rule for the NetTiller feature model: four verbs with one meaning each.
/// </summary>
/// <remarks>
/// <para>
/// A verb is a public static method in a public static class whose first <c>this</c> parameter is a feature builder: the
/// root <c>INetTillerBuilder</c>, a scope builder, or a type parameter constrained to one. A builder is any interface that
/// derives, directly or through other interfaces, from <c>IFeatureBuilder</c>; the derivation is read from the sources by
/// simple name, so a new scope interface is covered the moment it is declared.
/// </para>
/// <para>
/// Findings: the name starts with <c>Use</c>, <c>Add</c>, <c>Remove</c>, <c>Update</c> or <c>Configure</c> followed by an
/// upper-case letter (or ends there); <c>Configure&lt;Area&gt;</c> takes exactly <c>Action&lt;I...Builder&gt;</c> and returns
/// its receiver; a verb defined on a scope returns the scope type; <c>Use</c> only records exclusive seams, <c>Add</c> and
/// <c>Remove</c> only keyed, multi or ordered seams (<c>Update</c> may touch any kind, for example the options of the active
/// protocol); a seam constant must be known to <c>FeatureSeams</c>; and no two projects define the same method name on the
/// same receiver, because the second would make every call ambiguous in a host that references both.
/// </para>
/// <para>
/// The seam of a verb is read from the <c>FeatureSeams.NAME</c> constants that its body refers to; a verb that refers to none (it delegates to another verb, or it records on a seam of a package, which is not a well-known seam and whose items are
/// additive) is checked for shape only. The helpers <c>RecordFeature</c>, <c>RecordFinding</c> and
/// <c>RequireFeature</c> are not verbs and are exempt by name. Every allowance must still be needed: an allowance that no
/// finding uses any more is itself a finding, so deleting the last off-convention verb forces the list to shrink.
/// </para>
/// <para>
/// The scan root is the whole product, so the umbrella package and the vendor projects of the device drivers (<c>src/nettiller/Drivers</c>) are read like every other project: their verbs on <c>IDriversBuilder</c> and on any other scope are judged against
/// the seam table of <see cref="SEAMS_FILE"/>. The caller attributes a file to the project whose folder is the longest prefix of its path, so a vendor folder below the umbrella folder is a project of its
/// own for the name-clash rule.
/// </para>
/// </remarks>
internal static class FeatureVerbRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "feature-verb";

	/// <summary>
	/// The root of the builder family; an interface derives from it to become a feature builder.
	/// </summary>
	public const string ROOT_INTERFACE = "IFeatureBuilder";

	/// <summary>
	/// The folder that the rule scans.
	/// </summary>
	public const string SCAN_ROOT = "src/nettiller";

	/// <summary>
	/// The file that declares the seam constants and their kinds.
	/// </summary>
	public const string SEAMS_FILE = "src/nettiller/Core/Features/FeatureSeams.cs";

	private static readonly ImmutableArray<string> _prefixes = ["Use", "Add", "Remove", "Update", "Configure"];

	private static readonly ImmutableArray<string> _collectionVerbs = ["Add", "Remove", "Update"];

	private static readonly FrozenSet<string> _exemptNames = FrozenSet.Create(StringComparer.Ordinal, "RecordFeature", "RecordFinding", "RequireFeature");

	private static readonly FrozenSet<string> _exclusiveKinds = FrozenSet.Create(StringComparer.Ordinal, "Exclusive", "ExclusivePerKey");

	private static readonly FrozenSet<string> _collectionKinds = FrozenSet.Create(StringComparer.Ordinal, "Keyed", "Multi", "Ordered");

	/// <summary>
	/// Gets the verb names that still break the conventions. Each entry says which change removes it; the list is empty when every verb follows them.
	/// </summary>
	public static ImmutableArray<FeatureVerbAllowance> Allowances { get; } = [];

	/// <summary>
	/// Gets the builder interfaces whose members are the verbs of one collection: every method they declare is an <c>Add</c>, <c>Remove</c> or <c>Update</c> and every property is read-only. Add the name of an interface here
	/// when it is declared; the rule fails on a name that no source declares.
	/// </summary>
	public static ImmutableArray<string> CollectionBuilders { get; } = ["IDriversBuilder", "ITemplatesBuilder"];

	/// <summary>
	/// Determines whether a method name is one of the helpers that record and check features, which are not verbs.
	/// </summary>
	/// <param name="name">The method name.</param>
	/// <returns><see langword="true"/> for <c>RecordFeature</c>, <c>RecordFinding</c> and <c>RequireFeature</c>.</returns>
	public static bool IsHelperName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return _exemptNames.Contains(name);
	}

	/// <summary>
	/// Checks the members that the collection builders declare: each method starts with <c>Add</c>, <c>Remove</c> or <c>Update</c> followed by an upper-case letter (or ends there), and no property or indexer can be written.
	/// </summary>
	/// <param name="files">The parsed sources to read the interfaces from.</param>
	/// <param name="interfaces">The simple names of the collection builder interfaces, from <see cref="CollectionBuilders"/>.</param>
	/// <returns>One finding per member that breaks the convention and one per listed interface that no source declares, in the order of the interfaces.</returns>
	/// <remarks>
	/// Only the members that the interface declares itself are read; what it inherits from <c>IFeatureBuilder</c> is judged where it is declared. A property is writable when it has a <c>set</c> or <c>init</c> accessor, and a property
	/// with an expression body or only a getter is read-only.
	/// </remarks>
	public static IReadOnlyList<SourceViolation> CheckCollectionBuilders(IEnumerable<CSharpSourceFile> files, IReadOnlyCollection<string> interfaces)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(interfaces);

		CSharpSourceFile[] sources = [.. files.OrderBy(static file => file.RelativePath, StringComparer.Ordinal)];
		List<SourceViolation> violations = [];

		foreach (string name in interfaces)
		{
			bool found = false;

			foreach (CSharpSourceFile file in sources)
			{
				foreach (InterfaceDeclarationSyntax declaration in file.Tree.GetRoot().DescendantNodes().OfType<InterfaceDeclarationSyntax>().Where(declaration => declaration.Identifier.ValueText == name))
				{
					found = true;

					foreach (MemberDeclarationSyntax member in declaration.Members)
					{
						switch (member)
						{
							case MethodDeclarationSyntax method when !HasVerbPrefix(method.Identifier.ValueText, _collectionVerbs):
								violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(method), RULE, $"{name}.{method.Identifier.ValueText} must start with Add, Remove or Update followed by a capital letter: the members of a collection builder are the verbs of one collection."));
								break;
							case PropertyDeclarationSyntax property when IsWritable(property.AccessorList):
								violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(property), RULE, $"{name}.{property.Identifier.ValueText} must be read-only: a collection builder exposes no writable property."));
								break;
							case IndexerDeclarationSyntax indexer when IsWritable(indexer.AccessorList):
								violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(indexer), RULE, $"{name}.this[] must be read-only: a collection builder exposes no writable indexer."));
								break;
						}
					}
				}
			}

			if (!found)
			{
				violations.Add(new SourceViolation(SCAN_ROOT, 0, RULE, $"The collection builder '{name}' is not declared in the sources: remove it from the list of collection builders, or restore the interface."));
			}
		}

		return violations;
	}

	/// <summary>
	/// Finds the feature builder interfaces: <see cref="ROOT_INTERFACE"/> and every interface that derives from it.
	/// </summary>
	/// <param name="files">The parsed sources to read the interface declarations from.</param>
	/// <returns>The simple names of the builder interfaces.</returns>
	public static FrozenSet<string> FindBuilderInterfaces(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		List<(string Name, string[] Bases)> interfaces =
		[
			.. files
				.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<InterfaceDeclarationSyntax>())
				.Select(static declaration => (Name: declaration.Identifier.ValueText, Bases: declaration.BaseList?.Types.Select(static type => SimpleName(type.Type)).ToArray() ?? [])),
		];

		HashSet<string> builders = new(StringComparer.Ordinal) { ROOT_INTERFACE };
		bool changed = true;

		while (changed)
		{
			changed = false;

			foreach ((string name, string[] bases) in interfaces)
			{
				if (!builders.Contains(name) && bases.Any(builders.Contains))
				{
					builders.Add(name);
					changed = true;
				}
			}
		}

		return builders.ToFrozenSet(StringComparer.Ordinal);
	}

	/// <summary>
	/// Collects every feature verb of the given sources.
	/// </summary>
	/// <param name="files">The parsed sources.</param>
	/// <param name="builders">The builder interface names from <see cref="FindBuilderInterfaces"/>.</param>
	/// <param name="projectOf">Maps a repository-relative file path to the folder of its project.</param>
	/// <returns>The verbs in file and line order.</returns>
	public static IReadOnlyList<FeatureVerb> CollectVerbs(IEnumerable<CSharpSourceFile> files, FrozenSet<string> builders, Func<string, string> projectOf)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(builders);
		ArgumentNullException.ThrowIfNull(projectOf);

		List<FeatureVerb> verbs = [];

		foreach (CSharpSourceFile file in files.OrderBy(static file => file.RelativePath, StringComparer.Ordinal))
		{
			foreach (ClassDeclarationSyntax type in file.Tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
			{
				if (!IsPublicStatic(type.Modifiers, requireStatic: true))
				{
					continue;
				}

				foreach (MethodDeclarationSyntax method in type.Members.OfType<MethodDeclarationSyntax>())
				{
					FeatureVerb? verb = ToVerb(file, method, builders, projectOf);

					if (verb is not null)
					{
						verbs.Add(verb);
					}
				}
			}
		}

		return verbs;
	}

	/// <summary>
	/// Reads the kind of every seam constant from the source of <c>FeatureSeams</c>.
	/// </summary>
	/// <param name="seams">The parsed <c>FeatureSeams</c> source.</param>
	/// <returns>The constant name mapped to the name of its <c>SeamKind</c> member.</returns>
	public static IReadOnlyDictionary<string, string> ParseSeamKinds(CSharpSourceFile seams)
	{
		ArgumentNullException.ThrowIfNull(seams);

		Dictionary<string, string> kinds = new(StringComparer.Ordinal);

		foreach (AssignmentExpressionSyntax assignment in seams.Tree.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>())
		{
			if (assignment.Left is ImplicitElementAccessSyntax access
				&& access.ArgumentList.Arguments.Count == 1
				&& access.ArgumentList.Arguments[0].Expression is IdentifierNameSyntax constant
				&& assignment.Right is MemberAccessExpressionSyntax kind
				&& kind.Expression is IdentifierNameSyntax { Identifier.ValueText: "SeamKind" })
			{
				kinds[constant.Identifier.ValueText] = kind.Name.Identifier.ValueText;
			}
		}

		return kinds;
	}

	/// <summary>
	/// Checks the verbs against the conventions.
	/// </summary>
	/// <param name="verbs">The verbs from <see cref="CollectVerbs"/>.</param>
	/// <param name="builders">The builder interface names.</param>
	/// <param name="seamKinds">The seam kinds from <see cref="ParseSeamKinds"/>.</param>
	/// <param name="allowances">The tolerated verb names.</param>
	/// <returns>One violation per broken convention, plus one per allowance that is no longer needed.</returns>
	public static IReadOnlyList<SourceViolation> Check(
		IReadOnlyList<FeatureVerb> verbs,
		FrozenSet<string> builders,
		IReadOnlyDictionary<string, string> seamKinds,
		IReadOnlyCollection<FeatureVerbAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(verbs);
		ArgumentNullException.ThrowIfNull(builders);
		ArgumentNullException.ThrowIfNull(seamKinds);
		ArgumentNullException.ThrowIfNull(allowances);

		List<SourceViolation> violations = [];
		HashSet<string> usedAllowances = new(StringComparer.Ordinal);
		FrozenSet<string> allowed = allowances.Select(static allowance => allowance.Method).ToFrozenSet(StringComparer.Ordinal);

		foreach (FeatureVerb verb in verbs.Where(static verb => !_exemptNames.Contains(verb.Name)))
		{
			List<SourceViolation> own = [.. CheckVerb(verb, builders, seamKinds)];

			if (own.Count > 0 && allowed.Contains(verb.Name))
			{
				usedAllowances.Add(verb.Name);
				continue;
			}

			violations.AddRange(own);
		}

		violations.AddRange(CheckNameClashes(verbs.Where(static verb => !_exemptNames.Contains(verb.Name) && !verb.IsGenericReceiver)));

		foreach (FeatureVerbAllowance allowance in allowances.Where(allowance => !usedAllowances.Contains(allowance.Method)))
		{
			violations.Add(new SourceViolation(SEAMS_FILE, 1, RULE, $"The allowance for '{allowance.Method}' is not needed any more: no verb of that name breaks a convention; delete the entry."));
		}

		return violations;
	}

	private static IEnumerable<SourceViolation> CheckVerb(FeatureVerb verb, FrozenSet<string> builders, IReadOnlyDictionary<string, string> seamKinds)
	{
		string? prefix = _prefixes.FirstOrDefault(prefix => StartsWithVerb(verb.Name, prefix));

		if (prefix is null)
		{
			yield return Violation(verb, $"'{verb.Name}' must start with Use, Add, Remove, Update or Configure followed by a capital letter.");
			yield break;
		}

		bool onScope = !verb.IsGenericReceiver && verb.Receiver != "INetTillerBuilder" && verb.Receiver != ROOT_INTERFACE;

		if (prefix == "Configure")
		{
			string expected = verb.ParameterTypes.Length == 1 ? verb.ParameterTypes[0] : string.Empty;
			bool delegateOk = expected.StartsWith("Action<", StringComparison.Ordinal)
				&& expected.EndsWith('>')
				&& builders.Contains(expected["Action<".Length..^1]);

			if (verb.ParameterTypes.Length != 1 || !delegateOk)
			{
				yield return Violation(verb, $"'{verb.Name}' opens a scope: it takes exactly one Action<I...Builder> parameter and nothing else.");
			}
		}

		if ((prefix == "Configure" || onScope) && verb.ReturnType != verb.Receiver)
		{
			yield return Violation(verb, $"'{verb.Name}' must return its receiver type {verb.Receiver} so calls chain; it returns {verb.ReturnType}.");
		}

		foreach (string seam in verb.Seams)
		{
			if (!seamKinds.TryGetValue(seam, out string? kind))
			{
				yield return Violation(verb, $"'{verb.Name}' refers to FeatureSeams.{seam}, which has no declared kind.");
			}
			else if (CheckSeamKind(verb, prefix, seam, kind) is { } violation)
			{
				yield return violation;
			}
		}
	}

	private static SourceViolation? CheckSeamKind(FeatureVerb verb, string prefix, string seam, string kind)
	{
		if (prefix == "Use" && !_exclusiveKinds.Contains(kind))
		{
			return Violation(verb, $"'{verb.Name}' selects the {kind} seam {seam}: Use is for exclusive seams only; use Add.");
		}

		if (prefix is "Add" or "Remove" && !_collectionKinds.Contains(kind))
		{
			return Violation(verb, $"'{verb.Name}' changes the {kind} seam {seam}: {prefix} is for keyed, multi or ordered seams only; use Use.");
		}

		return null;
	}

	private static IEnumerable<SourceViolation> CheckNameClashes(IEnumerable<FeatureVerb> verbs)
	{
		foreach (IGrouping<(string Receiver, string Name), FeatureVerb> group in verbs.GroupBy(static verb => (verb.Receiver, verb.Name)))
		{
			string[] projects = [.. group.Select(static verb => verb.Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

			if (projects.Length > 1)
			{
				foreach (FeatureVerb verb in group.Skip(1))
				{
					yield return Violation(verb, $"'{verb.Name}' on {verb.Receiver} is defined in more than one project ({string.Join(", ", projects)}): a host that references both cannot call it.");
				}
			}
		}
	}

	private static FeatureVerb? ToVerb(CSharpSourceFile file, MethodDeclarationSyntax method, FrozenSet<string> builders, Func<string, string> projectOf)
	{
		if (!IsPublicStatic(method.Modifiers, requireStatic: true) || method.ParameterList.Parameters.Count == 0)
		{
			return null;
		}

		ParameterSyntax first = method.ParameterList.Parameters[0];

		if (!first.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.ThisKeyword)) || first.Type is null)
		{
			return null;
		}

		string receiver = SimpleName(first.Type);
		bool generic = method.TypeParameterList?.Parameters.Any(parameter => parameter.Identifier.ValueText == receiver) == true;

		if (generic)
		{
			bool constrained = method.ConstraintClauses
				.Where(clause => clause.Name.Identifier.ValueText == receiver)
				.SelectMany(static clause => clause.Constraints.OfType<TypeConstraintSyntax>())
				.Any(constraint => builders.Contains(SimpleName(constraint.Type)));

			if (!constrained)
			{
				return null;
			}
		}
		else if (!builders.Contains(receiver))
		{
			return null;
		}

		ImmutableArray<string> seams =
		[
			.. method.DescendantNodes()
				.OfType<MemberAccessExpressionSyntax>()
				.Where(static access => access.Expression is IdentifierNameSyntax { Identifier.ValueText: "FeatureSeams" })
				.Select(static access => access.Name.Identifier.ValueText)
				.Distinct(StringComparer.Ordinal),
		];

		return new FeatureVerb(
			file.RelativePath,
			CSharpSourceFile.LineOf(method),
			projectOf(file.RelativePath),
			method.Identifier.ValueText,
			receiver,
			generic,
			method.ReturnType.ToString(),
			[.. method.ParameterList.Parameters.Skip(1).Select(static parameter => parameter.Type?.ToString() ?? string.Empty)],
			seams);
	}

	// A name starts with a verb when the verb is the whole name or is followed by an upper-case letter, so Add and RemoveGroup do, and Adds and Addition do not.
	private static bool StartsWithVerb(string name, string verb) =>
		name.StartsWith(verb, StringComparison.Ordinal) && (name.Length == verb.Length || char.IsUpper(name[verb.Length]));

	private static bool HasVerbPrefix(string name, ImmutableArray<string> verbs) => verbs.Any(verb => StartsWithVerb(name, verb));

	private static bool IsWritable(AccessorListSyntax? accessors) =>
		accessors?.Accessors.Any(static accessor => accessor.IsKind(SyntaxKind.SetAccessorDeclaration) || accessor.IsKind(SyntaxKind.InitAccessorDeclaration)) == true;

	private static bool IsPublicStatic(SyntaxTokenList modifiers, bool requireStatic) =>
		modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.PublicKeyword))
		&& (!requireStatic || modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.StaticKeyword)));

	private static string SimpleName(TypeSyntax type) => type switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		GenericNameSyntax generic => generic.Identifier.ValueText,
		QualifiedNameSyntax qualified => SimpleName(qualified.Right),
		NullableTypeSyntax nullable => SimpleName(nullable.ElementType),
		_ => type.ToString(),
	};

	private static SourceViolation Violation(FeatureVerb verb, string detail) => new(verb.File, verb.Line, RULE, detail);
}
