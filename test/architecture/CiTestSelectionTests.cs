// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// What CI selects from the lab projects: the opt-in tier (<c>Lab=Gated</c>, the classes whose images come from a vendor account) must not be run by any test run of CI. See
/// <see cref="CiTestSelectionRules"/> for the semantics of the filter that the rule evaluates and for why it judges the steps of the lab projects only.
/// </summary>
/// <remarks>
/// The controls below feed filters, sample configs and mutations of the real config to the same rule function, so a rule that stopped matching turns the suite red.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CiTestSelectionTests
{
	private const string LAB_PROJECT = "test/lab/Lab.Tests.csproj";

	private const string UNIT_PROJECT = "test/unit/Unit.Tests.csproj";

	private const string GATED_EXCLUSION = " --filter-not-trait Lab=Gated";

	/// <summary>
	/// Verifies that no test run of a lab project in the real config selects a class with <c>Category=Docker</c>, <c>Category=ContainerLab</c> and <c>Lab=Gated</c>, and that every lab project has a run.
	/// </summary>
	[Fact]
	public void TestRuns_OfTheRealConfig_NeverSelectAGatedClass()
	{
		CiConfig config = CiConfig.Read();

		List<string> violations = CiTestSelectionRules.FindViolations(config);

		Assert.All(CiTestSelectionRules.LabTestProjects, project => Assert.Contains(config.Runs, pair => pair.Run.Project == project));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("test runs of the lab projects that would run a Gated class", violations));
	}

	/// <summary>Verifies that no run of the real config needs Linux containers on Windows, and that the script keeps the container tiers out there.</summary>
	[Fact]
	public void WindowsRuns_OfTheRealConfig_SelectNoContainerTier()
	{
		List<string> violations = CiTestSelectionRules.FindWindowsContainerViolations(CiConfig.Read(), CiWorkflowText.Read(CiConfig.SCRIPT_PATH));

		Assert.True(violations.Count == 0, ViolationMessage.Describe("Windows runs that need Linux containers", violations));
	}

	/// <summary>Control: a run that asks for a container tier and runs on Windows is reported, one limited to Linux is not, and so is a script without the exclusion.</summary>
	/// <param name="filter">The filter of the run.</param>
	/// <param name="os">The operating system of the group.</param>
	/// <param name="script">The text of the script.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("--filter-trait Category=Docker", "windows", CiConfig.WINDOWS_EXCLUSION_LINE, 1)]
	[InlineData("--filter-trait Category=ContainerLab", "windows", CiConfig.WINDOWS_EXCLUSION_LINE, 1)]
	[InlineData("--filter-trait Lab=VyOS", "windows", CiConfig.WINDOWS_EXCLUSION_LINE, 1)]
	[InlineData("--filter-trait Category=Docker", "linux", CiConfig.WINDOWS_EXCLUSION_LINE, 0)]
	[InlineData("--filter-trait Category=Slow", "windows", CiConfig.WINDOWS_EXCLUSION_LINE, 0)]
	[InlineData("", "windows", "dotnet $assembly", 1)]
	public void WindowsRule_ReportsARunThatNeedsContainers(string filter, string os, string script, int expected)
	{
		List<string> violations = CiTestSelectionRules.FindWindowsContainerViolations(Config(UNIT_PROJECT, filter, os), script);

		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Control: a group with a runtime may run the Docker category on Windows, and no lab tier.</summary>
	/// <param name="project">The project of the run.</param>
	/// <param name="filter">The filter of the run.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData(UNIT_PROJECT, "--filter-trait Category=Docker", 0)]
	[InlineData(UNIT_PROJECT, "--filter-trait Category=ContainerLab", 1)]
	[InlineData("test/foundation/ContainerLab/ContainerLab.Tests.csproj", "--filter-trait Category=Docker", 0)]
	[InlineData("test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj", "--filter-trait Category=Docker", 1)]
	[InlineData("test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj", "--filter-trait Category=Docker --filter-not-trait Category=ContainerLab", 0)]
	public void WindowsRule_AllowsDockerTestsOnARuntime(string project, string filter, int expected)
	{
		CiConfig config = CiConfig.Parse(
			$$"""{ "groups": [ { "id": "sample", "os": ["windows"], "windowsRuntime": "wsl", "runs": [ { "name": "one", "title": "One", "project": "{{project}}", "filter": "{{filter}}" } ] } ] }""");

		List<string> violations = CiTestSelectionRules.FindWindowsContainerViolations(
			config, CiConfig.WINDOWS_EXCLUSION_LINE);

		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Verifies that no workflow runs tests past the config, and that such a command would be seen.</summary>
	[Fact]
	public void Workflows_RunNoTestPastTheConfig()
	{
		Assert.All(
			new[] { CiWorkflowText.MAIN, CiWorkflowText.BUILD, CiWorkflowText.TEST, CiWorkflowText.AOT, CiWorkflowText.VERIFY },
			path => Assert.Empty(CiTestSelectionRules.FindDirectTestCommands(CiWorkflowText.Read(path))));
		Assert.Single(CiTestSelectionRules.FindDirectTestCommands($"        run: dotnet test --project {LAB_PROJECT}"));
	}

	/// <summary>
	/// Verifies that the list of lab projects is true to the sources: a test project has a class with the trait attribute for the category <c>ContainerLab</c> exactly when it is in the list, so the rule judges the
	/// steps of every project that could hold a Gated class and of no other.
	/// </summary>
	[Fact]
	public void LabTestProjects_AreTheProjectsWithAContainerLabClass()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations = CiTestSelectionRules.FindLabProjectViolations(root);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("lab projects and the sources", violations));
	}

	/// <summary>
	/// Control (fixture): the scan for the trait attribute reads the syntax tree, so the attribute counts in code (alone or in a list, with a namespace-qualified name) and the same words in a comment, a documentation
	/// comment, a string or another category do not.
	/// </summary>
	/// <param name="source">The C# source.</param>
	/// <param name="found">Whether the scan must find the attribute.</param>
	[Theory]
	[InlineData("[Trait(\"Category\", \"ContainerLab\")]\npublic class A { }", true)]
	[InlineData("[Collection(\"x\"), Xunit.Trait(\"Category\", \"ContainerLab\")]\npublic class A { }", true)]
	[InlineData("[TraitAttribute(\"Category\", \"ContainerLab\")]\npublic class A { }", true)]
	[InlineData("/// <summary>[Trait(\"Category\", \"ContainerLab\")]</summary>\npublic class A { }", false)]
	[InlineData("// [Trait(\"Category\", \"ContainerLab\")]\npublic class A { }", false)]
	[InlineData("public class A { public const string TEXT = \"[Trait(\\\"Category\\\", \\\"ContainerLab\\\")]\"; }", false)]
	[InlineData("[Trait(\"Category\", \"Docker\")]\npublic class A { }", false)]
	[InlineData("[Trait(\"Lab\", \"ContainerLab\")]\npublic class A { }", false)]
	public void HasContainerLabTrait_ReadsTheSyntaxTreeAndNotTheText(string source, bool found)
	{
		// Arrange
		Assert.NotNull(source);

		// Act
		bool result = CiTestSelectionRules.HasContainerLabTrait(source);

		// Assert
		Assert.Equal(found, result);
	}

	/// <summary>
	/// Verifies the semantics of the filter against a class with <c>Category=Docker</c>, <c>Category=ContainerLab</c> and <c>Lab=Gated</c>: repeated <c>--filter-trait</c> options are alternatives, a matching
	/// <c>--filter-not-trait</c> leaves the class out, and a filter without a <c>--filter-trait</c> option (or none at all) selects what is not excluded.
	/// </summary>
	/// <param name="options">The filter options.</param>
	/// <param name="selected">Whether the class is selected.</param>
	[Theory]
	[InlineData("", true)]
	[InlineData("--filter-not-trait Category=Docker", false)]
	[InlineData("--filter-not-trait Category=Slow", true)]
	[InlineData("--filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData("--filter-trait Category=Docker", true)]
	[InlineData("--filter-trait Category=ContainerLab", true)]
	[InlineData("--filter-trait Category=Slow", false)]
	[InlineData("--filter-trait Category=Slow --filter-trait Lab=Gated", true)]
	[InlineData("--filter-trait Lab=Gated", true)]
	[InlineData("--filter-trait Lab=MikroTik", false)]
	[InlineData("--filter-trait Lab=gated", false)]
	[InlineData("--filter-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData("--filter-trait Category=Slow --filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData("--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik", true)]
	[InlineData("--filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Mixed --filter-not-trait Lab=SrLinux --filter-not-trait Lab=MikroTik", true)]
	[InlineData("--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated", false)]
	[InlineData("--filter-trait Category=Docker --filter-trait Lab=Gated --filter-not-trait Lab=Gated", false)]
	[InlineData("--filter-trait Category=Docker --filter-not-trait \"Lab=Gated\"", true)]
	[InlineData("--filter-trait \"Category=Docker\"", true)]
	public void Evaluate_AppliesTheSemanticsOfTheRunner(string options, bool selected)
	{
		// Arrange
		Assert.NotNull(options);
		(string Name, string Value)[] traits = CiTestSelectionRules.ClassTraits("Gated");

		// Act
		SelectionResult result = CiTestSelectionRules.Evaluate(options, traits);

		// Assert
		Assert.Equal(selected ? SelectionVerdict.Selected : SelectionVerdict.NotSelected, result.Verdict);
	}

	/// <summary>
	/// Verifies that a step without a filter at all selects the class, and that an option the rule does not evaluate is reported instead of passed.
	/// </summary>
	/// <param name="options">The filter options; <see langword="null"/> is a step without a filter.</param>
	/// <param name="verdict">The name of the expected <see cref="SelectionVerdict"/>.</param>
	[Theory]
	[InlineData(null, "Selected")]
	[InlineData("--filter-query Foo", "Unjudgeable")]
	[InlineData("--filter-class Foo", "Selected")]
	[InlineData("--filter-trait", "Unjudgeable")]
	[InlineData("--filter-trait Category", "Unjudgeable")]
	[InlineData("--filter-not-trait =Docker", "Unjudgeable")]
	[InlineData("--treenode-filter /*/*/*/*", "Unjudgeable")]
	[InlineData("--no-restore --filter-trait Lab=MikroTik", "NotSelected")]
	public void Evaluate_JudgesAMissingFilterAndReportsAnOptionItDoesNotKnow(string? options, string verdict)
	{
		// Arrange
		(string Name, string Value)[] traits = CiTestSelectionRules.ClassTraits("Gated");

		// Act
		SelectionResult result = CiTestSelectionRules.Evaluate(options, traits);

		// Assert
		SelectionVerdict expected = Enum.Parse<SelectionVerdict>(verdict);
		Assert.Equal(expected, result.Verdict);
		Assert.Equal(expected == SelectionVerdict.Unjudgeable, result.Reason is not null);
	}

	/// <summary>
	/// Control (fixture): the filter of a run of a lab project is reported when it would select a Gated class and accepted when it excludes the family. A run of a project that holds no lab class is not judged.
	/// </summary>
	/// <param name="project">The test project of the run.</param>
	/// <param name="filter">The filter of the run.</param>
	/// <param name="reported">Whether the rule must report the run.</param>
	[Theory]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker --filter-not-trait Lab=Gated", false)]
	[InlineData(LAB_PROJECT, "--filter-not-trait Category=Docker", false)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated", false)]
	[InlineData(LAB_PROJECT, "--filter-trait Lab=Gated", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Lab=MikroTik", false)]
	[InlineData(LAB_PROJECT, "", true)]
	[InlineData(LAB_PROJECT, "--filter-query Foo", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker --filter-not-trait \"Lab=Gated\"", true)]
	[InlineData(UNIT_PROJECT, "", false)]
	[InlineData(UNIT_PROJECT, "--filter-trait Category=Docker", false)]
	public void Rule_JudgesTheFilterOfARunOfALabProject(string project, string filter, bool reported)
	{
		List<string> violations = CiTestSelectionRules.FindViolations(Config(project, filter, "linux"), [LAB_PROJECT]);

		Assert.Equal(reported, violations.Count > 0);
		Assert.All(violations, static violation => Assert.StartsWith("test-a: the run 'Sample'", violation, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutation of the real config): dropping the Gated exclusion from the catch-all group of any lab tier turns the rule red and names the group.
	/// </summary>
	/// <param name="group">The catch-all group that loses the exclusion.</param>
	[Theory]
	[InlineData("clab-other")]
	[InlineData("clab-dtfx-other")]
	[InlineData("live-other")]
	public void Rule_RealConfigWithoutTheGatedExclusion_IsReportedForTheGroup(string group)
	{
		JsonObject root = CiConfig.ReadJson();
		JsonNode run = root["groups"]!.AsArray().Single(node => node!["id"]!.GetValue<string>() == group)!["runs"]![0]!;
		string filter = run["filter"]!.GetValue<string>();
		run["filter"] = filter.Replace(GATED_EXCLUSION, string.Empty, StringComparison.Ordinal);

		List<string> violations = CiTestSelectionRules.FindViolations(CiConfig.Parse(root));

		Assert.Contains(GATED_EXCLUSION, filter, StringComparison.Ordinal);
		Assert.Contains(violations, violation => violation.StartsWith($"{group}: the run ", StringComparison.Ordinal));
	}

	private static CiConfig Config(string project, string filter, string os) => CiConfig.Parse(new JsonObject
	{
		["groups"] = new JsonArray(new JsonObject
		{
			["id"] = "test-a",
			["os"] = new JsonArray(os),
			["runs"] = new JsonArray(new JsonObject { ["name"] = "sample", ["title"] = "Sample", ["project"] = project, ["filter"] = filter }),
		}),
	});
}
