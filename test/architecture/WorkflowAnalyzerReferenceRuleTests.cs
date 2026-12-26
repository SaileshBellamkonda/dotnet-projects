// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>Proves that every project of the workflow product with workflow code references the analyzer, and that the rule sees what it must.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowAnalyzerReferenceRuleTests
{
	private const string PROJECT = "src/workflow/Feature/Feature.csproj";

	private const string SOURCE = "src/workflow/Feature/File.cs";

	private const string WORKFLOW = "class Sample : WorkflowBase<int, int> { }";

	private const string UNCHECKED_PROJECT = "<Project />";

	private const string CHECKED_PROJECT = """
		<Project><ItemGroup>
			<ProjectReference Include="..\Analyzers\Workflow.Analyzers.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" PrivateAssets="all" />
		</ItemGroup></Project>
		""";

	// The test package drives workflows from tests, it holds none of its own.
	private const string EXEMPT_FOLDER = "src/workflow/Testing/";

	[Fact]
	public void WorkflowProjectsWithWorkflowCode_ReferenceTheAnalyzer()
	{
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<string> files = [.. RepositoryFiles.Enumerate(root, "src/workflow").Where(static path => !path.StartsWith(EXEMPT_FOLDER, StringComparison.Ordinal))];

		IReadOnlyList<string> findings = WorkflowAnalyzerReferenceRules.Unchecked(
			files.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Select(path => (path, File.ReadAllText(Path.Combine(root, path)))),
			files.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Select(path => (path, RepositoryFiles.ReadText(root, path) ?? string.Empty)));

		Assert.True(findings.Count == 0, ViolationMessage.Describe("Projects with workflow code that do not reference Workflow.Analyzers as a private analyzer", [.. findings]));
	}

	[Theory]
	[InlineData(WORKFLOW)]
	[InlineData("class Sample : GoldBull.Workflow.WorkflowBase<int, int> { }")]
	[InlineData("class Sample : WorkflowDefinition { }")]
	[InlineData("class Sample { void Run(WorkflowRunContext context) { } }")]
	[InlineData("static class Sample { static void Run(this Engine.WorkflowRunContext? context) { } }")]
	[InlineData("class Sample { object Run = (WorkflowRunContext context) => context; }")]
	public void Control_WorkflowCodeWithoutTheAnalyzer_IsFound(string source)
		=> Assert.Equal(PROJECT, Assert.Single(WorkflowAnalyzerReferenceRules.Unchecked([(PROJECT, UNCHECKED_PROJECT)], [(SOURCE, source)])));

	[Theory]
	[InlineData("class Sample { WorkflowRunContext Context { get; } }")]
	[InlineData("class Sample : IWorkflowClient { }")]
	[InlineData("// class Sample : WorkflowBase<int, int> { }")]
	public void Control_OtherCode_NeedsNoAnalyzer(string source)
		=> Assert.Empty(WorkflowAnalyzerReferenceRules.Unchecked([(PROJECT, UNCHECKED_PROJECT)], [(SOURCE, source)]));

	[Fact]
	public void Control_ACheckedProject_IsNotFound()
		=> Assert.Empty(WorkflowAnalyzerReferenceRules.Unchecked([(PROJECT, CHECKED_PROJECT)], [(SOURCE, WORKFLOW)]));

	[Theory]
	[InlineData(" OutputItemType=\"Analyzer\"")]
	[InlineData(" ReferenceOutputAssembly=\"false\"")]
	[InlineData(" PrivateAssets=\"all\"")]
	public void Control_AReferenceThatMissesAPartOfTheForm_IsFound(string part)
		=> Assert.Single(WorkflowAnalyzerReferenceRules.Unchecked(
			[(PROJECT, CHECKED_PROJECT.Replace(part, string.Empty, StringComparison.Ordinal))],
			[(SOURCE, WORKFLOW)]));

	[Fact]
	public void Control_AFileOfAProjectBelowAnother_IsJudgedForTheNearest()
		=> Assert.Empty(WorkflowAnalyzerReferenceRules.Unchecked(
			[(PROJECT, UNCHECKED_PROJECT), ("src/workflow/Feature/Inner/Inner.csproj", CHECKED_PROJECT)],
			[("src/workflow/Feature/Inner/File.cs", WORKFLOW)]));
}
