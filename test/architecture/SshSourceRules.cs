// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rules that keep the <c>ssh</c> product free of global state and its packages apart.
/// </summary>
/// <remarks>
/// <para>
/// Mutable static state is a static field that is not <c>readonly</c>, a static property with a setter, a static
/// field-like event, and a static read-only field or get-only property whose declared type is an array or a mutable
/// collection. A read-only reference to another mutable object is not recognised.
/// </para>
/// <para>
/// Internals are opened only to test, benchmark and test-kit assemblies, so every package of the product is built on the
/// public contracts that a third party has.
/// </para>
/// </remarks>
internal static partial class SshSourceRules
{
	private static readonly FrozenSet<string> _mutableTypes = FrozenSet.Create(
		StringComparer.Ordinal,
		"List", "Dictionary", "HashSet", "SortedDictionary", "SortedList", "SortedSet", "LinkedList", "Queue", "Stack",
		"PriorityQueue", "ConcurrentDictionary", "ConcurrentQueue", "ConcurrentStack", "ConcurrentBag", "Collection",
		"IList", "ICollection", "IDictionary", "ISet");

	/// <summary>
	/// Finds the mutable static state a file declares.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One finding per declaration.</returns>
	public static IReadOnlyList<SourceViolation> FindMutableStaticState(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		return
		[
			.. file.Tree.GetRoot()
				.DescendantNodes()
				.OfType<MemberDeclarationSyntax>()
				.Where(static member => member.Modifiers.Any(SyntaxKind.StaticKeyword) && IsMutable(member))
				.Select(member => new SourceViolation(
					file.RelativePath,
					CSharpSourceFile.LineOf(member),
					"global state",
					$"'{NameOf(member)}' is mutable static state")),
		];
	}

	/// <summary>
	/// Finds the grants of a C# file that open internals to a production assembly.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <returns>One finding per grant.</returns>
	public static IReadOnlyList<SourceViolation> FindInternalsGrants(CSharpSourceFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		return
		[
			.. file.Tree.GetRoot()
				.DescendantNodes()
				.OfType<AttributeSyntax>()
				.Where(static attribute => attribute.Name.ToString().Split('.', ':')[^1] is "InternalsVisibleTo" or "InternalsVisibleToAttribute")
				.Select(static attribute => (
					Line: CSharpSourceFile.LineOf(attribute),
					Grantee: attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax literal
						? literal.Token.ValueText
						: attribute.ArgumentList?.ToString()))
				.Where(static grant => !IsTestAssembly(grant.Grantee))
				.Select(grant => Grant(file.RelativePath, grant.Line, grant.Grantee)),
		];
	}

	/// <summary>
	/// Finds the grants of a project, props or targets file that open internals to a production assembly.
	/// </summary>
	/// <param name="path">The path used in findings.</param>
	/// <param name="text">The XML text.</param>
	/// <returns>One finding per grant.</returns>
	public static IReadOnlyList<SourceViolation> FindInternalsGrantsInBuildFile(string path, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(text);

		XDocument document = XDocument.Parse(text);

		return
		[
			.. document.Descendants("InternalsVisibleTo")
				.Select(static item => item.Attribute("Include")?.Value)
				.Concat(document.Descendants("AssemblyAttribute")
					.Where(static item => item.Attribute("Include")?.Value.EndsWith("InternalsVisibleToAttribute", StringComparison.Ordinal) == true)
					.Select(static item => item.Attribute("_Parameter1")?.Value ?? item.Element("_Parameter1")?.Value))
				.Where(static grantee => !IsTestAssembly(grantee))
				.Select(grantee => Grant(path, 0, grantee)),
		];
	}

	private static SourceViolation Grant(string path, int line, string? grantee) =>
		new(path, line, "internals", $"internals are opened to '{grantee}', which is not a test assembly");

	// The naming properties around an assembly name, as in $(AssemblyNamePrefix), say nothing about its kind.
	private static bool IsTestAssembly(string? grantee) =>
		grantee is not null && TestAssemblyPattern().IsMatch(PropertyPattern().Replace(grantee, string.Empty).Split(',')[0].Trim());

	private static bool IsMutable(MemberDeclarationSyntax member) => member switch
	{
		FieldDeclarationSyntax field => !field.Modifiers.Any(SyntaxKind.ConstKeyword)
			&& (!field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || IsMutableType(field.Declaration.Type)),
		EventFieldDeclarationSyntax => true,
		PropertyDeclarationSyntax property => property.AccessorList is { } accessors
			&& (accessors.Accessors.Any(static accessor => accessor.IsKind(SyntaxKind.SetAccessorDeclaration))
				|| (IsMutableType(property.Type) && accessors.Accessors.All(static accessor => accessor.Body is null && accessor.ExpressionBody is null))),
		_ => false,
	};

	private static bool IsMutableType(TypeSyntax type) => type switch
	{
		ArrayTypeSyntax => true,
		NullableTypeSyntax nullable => IsMutableType(nullable.ElementType),
		QualifiedNameSyntax qualified => IsMutableType(qualified.Right),
		AliasQualifiedNameSyntax alias => IsMutableType(alias.Name),
		SimpleNameSyntax simple => _mutableTypes.Contains(simple.Identifier.Text),
		_ => false,
	};

	private static string NameOf(MemberDeclarationSyntax member) => member switch
	{
		BaseFieldDeclarationSyntax field => string.Join(", ", field.Declaration.Variables.Select(static variable => variable.Identifier.Text)),
		PropertyDeclarationSyntax property => property.Identifier.Text,
		_ => member.Kind().ToString(),
	};

	[GeneratedRegex(@"\$\([^)]*\)", RegexOptions.CultureInvariant)]
	private static partial Regex PropertyPattern();

	[GeneratedRegex(@"\.(?:Tests|Benchmarks|TestKit)$", RegexOptions.CultureInvariant)]
	private static partial Regex TestAssemblyPattern();
}
