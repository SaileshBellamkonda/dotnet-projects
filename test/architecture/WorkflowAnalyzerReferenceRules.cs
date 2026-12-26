// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rule that a project with workflow code is checked by the workflow analyzer, so that no later feature can add a workflow
/// which nothing checks.
/// </summary>
/// <remarks>
/// Workflow code is recognized by name in the syntax: a parameter of type <c>WorkflowRunContext</c>, or a class that names
/// <c>WorkflowBase</c> or <c>WorkflowDefinition</c> as its base.
/// </remarks>
internal static class WorkflowAnalyzerReferenceRules
{
	/// <summary>The project file of the analyzer.</summary>
	private const string ANALYZER_PROJECT = "Workflow.Analyzers.csproj";

	/// <summary>Finds the projects that hold workflow code and do not reference the analyzer.</summary>
	/// <param name="projects">The repository-relative path and the XML of each project file to judge.</param>
	/// <param name="sources">The repository-relative path and the text of each source file.</param>
	/// <returns>The path of each such project, ordered.</returns>
	internal static IReadOnlyList<string> Unchecked(
		IEnumerable<(string Path, string Xml)> projects,
		IEnumerable<(string Path, string Text)> sources)
	{
		List<(string Path, string Folder, bool Checked)> judged =
		[
			.. projects.Select(static project => (project.Path, project.Path[..(project.Path.LastIndexOf('/') + 1)], ReferencesAnalyzer(project.Xml))),
		];
		HashSet<string> findings = new(StringComparer.Ordinal);

		foreach ((string path, string text) in sources)
		{
			// A file belongs to the project in the nearest folder above it.
			(string Path, string Folder, bool Checked) owner = judged
				.Where(project => path.StartsWith(project.Folder, StringComparison.Ordinal))
				.OrderByDescending(static project => project.Folder.Length)
				.FirstOrDefault();

			if (owner.Path is not null && !owner.Checked && HasWorkflowCode(text))
			{
				findings.Add(owner.Path);
			}
		}

		return [.. findings.Order(StringComparer.Ordinal)];
	}

	// The reference has to run the analyzer, without its assembly and without a dependency in the package.
	private static bool ReferencesAnalyzer(string xml)
		=> XDocument.Parse(xml)
			.Descendants("ProjectReference")
			.Any(static reference =>
				(reference.Attribute("Include")?.Value.Replace('\\', '/').EndsWith("/" + ANALYZER_PROJECT, StringComparison.Ordinal) ?? false)
				&& Has(reference, "OutputItemType", "Analyzer")
				&& Has(reference, "ReferenceOutputAssembly", "false")
				&& Has(reference, "PrivateAssets", "all"));

	private static bool Has(XElement reference, string name, string value)
		=> string.Equals(reference.Attribute(name)?.Value ?? reference.Element(name)?.Value, value, StringComparison.OrdinalIgnoreCase);

	private static bool HasWorkflowCode(string text)
	{
		IEnumerable<Microsoft.CodeAnalysis.SyntaxNode> nodes = CSharpSyntaxTree.ParseText(text).GetRoot().DescendantNodes();

		return nodes.Any(static node => node switch
		{
			ParameterSyntax parameter => SimpleName(parameter.Type) == "WorkflowRunContext",
			ClassDeclarationSyntax type => type.BaseList?.Types.Any(static baseType => SimpleName(baseType.Type) is "WorkflowBase" or "WorkflowDefinition") ?? false,
			_ => false,
		});
	}

	private static string? SimpleName(TypeSyntax? type) => type switch
	{
		SimpleNameSyntax simple => simple.Identifier.Text,
		QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.Text,
		NullableTypeSyntax nullable => SimpleName(nullable.ElementType),
		_ => null,
	};
}
