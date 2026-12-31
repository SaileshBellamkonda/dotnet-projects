// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Every CI job ends after a bound, and the lab tier is split between the lab groups without a gap. See <see cref="CiTimeoutRules"/>.
/// </summary>
/// <remarks>The controls change the real config and feed it to the same rule function, so a rule that stopped matching turns the suite red.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CiTimeoutTests
{
	[Fact]
	public void Groups_OfTheRealConfig_HaveATimeoutAndOnlyTheLabGroupsSelectLabs()
	{
		List<string> violations = CiTimeoutRules.FindViolations(CiConfig.Read());

		Assert.True(violations.Count == 0, ViolationMessage.Describe("CI timeouts of the test groups", violations));
	}

	[Fact]
	public void LabFilters_OfTheRealConfig_SplitEachTierByFamily()
	{
		List<string> violations = CiTimeoutRules.FindLabSplitViolations(CiConfig.Read());

		Assert.True(violations.Count == 0, ViolationMessage.Describe("lab groups and the exclusions of the catch-all group", violations));
	}

	[Fact]
	public void IntegrationGroups_OfTheRealConfig_ExcludeTheLabTier()
	{
		List<string> violations = CiTimeoutRules.FindLabExclusionViolations(CiConfig.Read());

		Assert.True(violations.Count == 0, ViolationMessage.Describe("integration groups that could deploy a lab", violations));
	}

	[Fact]
	public void Workflows_GiveEveryJobATimeoutAndTakeThatOfAGroupFromItsMatrix()
	{
		foreach (string path in new[] { CiWorkflowText.MAIN, CiWorkflowText.BUILD, CiWorkflowText.TEST, CiWorkflowText.AOT, CiWorkflowText.VERIFY })
		{
			Dictionary<string, List<string>> jobs = CiWorkflowText.Jobs(CiWorkflowText.Read(path));

			Assert.NotEmpty(jobs);
			Assert.All(jobs, job => Assert.True(
				job.Value.Exists(static line => line.StartsWith("timeout-minutes:", StringComparison.Ordinal) || line.StartsWith("uses: ./.github/workflows/", StringComparison.Ordinal)),
				$"{path}: the job '{job.Key}' has no timeout-minutes"));
		}

		Assert.Contains("timeout-minutes: ${{ matrix.timeout }}", CiWorkflowText.Jobs(CiWorkflowText.Read(CiWorkflowText.TEST))["test"]);
	}

	[Theory]
	[InlineData("clab-vyos", "timeout", "0", "clab-vyos: the timeout '0'")]
	[InlineData("clab-dtfx-other", "timeout", "31", "clab-dtfx-other: the timeout '31'")]
	[InlineData("opsrotaplus", "timeout", null, "opsrotaplus: the timeout ''")]
	[InlineData("live-other", "id", "live-more", "live-other: the group is missing")]
	[InlineData("live-other", "id", "live-more", "live-more: selects the lab tier but is not one of the lab groups")]
	public void Rules_ReportASpoiledGroup(string group, string key, string? value, string expected)
	{
		Assert.NotNull(key);
		JsonObject root = CiConfig.ReadJson();
		GroupOf(root, group)[key] = value is null ? null : key == "timeout" ? JsonValue.Create(int.Parse(value, CultureInfo.InvariantCulture)) : JsonValue.Create(value);

		List<string> violations = CiTimeoutRules.FindViolations(CiConfig.Parse(root));

		Assert.Contains(violations, violation => violation.StartsWith(expected, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("clab-mikrotik", "--filter-trait Lab=MikroTik --filter-trait Lab=Gated")]
	[InlineData("clab-dtfx-vyos", "--filter-trait Category=ContainerLab")]
	[InlineData("clab-mixed", "--filter-trait Lab=Mixed")]
	[InlineData("clab-dtfx-mixed-linkfault", "--filter-trait Lab=Mixed --filter-method *.LinkFault_*")]
	[InlineData("clab-other", "--filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Mixed --filter-not-trait Lab=SrLinux --filter-not-trait Lab=MikroTik")]
	[InlineData("clab-dtfx-other", "--filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Mixed --filter-not-trait Lab=SrLinux --filter-not-trait Lab=Gated")]
	[InlineData("live-other", "--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated --filter-not-trait Lab=Ghost")]
	[InlineData("live-other", "--filter-trait Category=ContainerLab --filter-trait Lab=Gated --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated")]
	public void LabSplit_ReportsAFilterThatLeavesAGapOrRunsAFamilyTwice(string group, string filter)
	{
		JsonObject root = CiConfig.ReadJson();
		GroupOf(root, group)["runs"]![0]!["filter"] = filter;

		List<string> violations = CiTimeoutRules.FindLabSplitViolations(CiConfig.Parse(root));

		Assert.StartsWith($"{group}: the filter", Assert.Single(violations), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("nettiller-standalone")]
	[InlineData("nettiller-workflow")]
	[InlineData("nettiller-workflow-docker")]
	[InlineData("nettiller-dtfx")]
	[InlineData("nettiller-dtfx-docker")]
	public void LabExclusion_ReportsARunWithoutTheExclusion(string group)
	{
		JsonObject root = CiConfig.ReadJson();
		GroupOf(root, group)["runs"]![0]!["filter"] = "--filter-trait Category=Docker";

		List<string> violations = CiTimeoutRules.FindLabExclusionViolations(CiConfig.Parse(root));

		Assert.StartsWith($"{group}: the filter", Assert.Single(violations), StringComparison.Ordinal);
	}

	private static JsonObject GroupOf(JsonObject root, string id) =>
		root["groups"]!.AsArray().Select(static node => node!.AsObject()).Single(group => group["id"]!.GetValue<string>() == id);
}
