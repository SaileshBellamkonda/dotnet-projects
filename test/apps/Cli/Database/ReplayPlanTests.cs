// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of a plan that replays the old scripts of a schema past a break. The notation is the one of
/// <see cref="DeploymentPlanTests"/>; a <c>*</c> marks a replayed script.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplayPlanTests
{
	private static readonly string[] _broken =
	[
		"core/1",
		"core/2 ! logging/3",
		"logging/1 < core/1",
		"logging/2",
		"logging/3 < core/2",
		"logging/4",
		"opsrotaplus/1 < logging/1",
	];

	[Theory]
	[InlineData("core=2", "", "logging/1*+logging/2*+logging/3* opsrotaplus/1 logging/4")]
	[InlineData("core=2", "logging", "logging/1*+logging/2*+logging/3* logging/4")]
	// A required schema is replayed up to the repair, not only up to the script that is required.
	[InlineData("core=2", "opsrotaplus", "logging/1*+logging/2*+logging/3* opsrotaplus/1")]
	// An installed schema that is behind the break replays what it lacks.
	[InlineData("core=2,logging=1", "", "logging/2*+logging/3* opsrotaplus/1 logging/4")]
	// The repair alone is owed, which needs no replay.
	[InlineData("core=2,logging=2", "", "opsrotaplus/1 logging/3 logging/4")]
	[InlineData("core=2,logging=3", "", "opsrotaplus/1 logging/4")]
	// Before the break there is nothing to replay.
	[InlineData("core=1", "", "logging/1 opsrotaplus/1 logging/2 core/2+logging/3 logging/4")]
	[InlineData("core=2", "core", "")]
	public void Plan_Replay_RunsTheOldScriptsAndTheRepairInOneGroup(string installed, string selected, string expected) =>
		AssertPlan(Load(_broken), installed, selected, expected);

	[Theory]
	[InlineData("logging/full/3 < core/2", "logging/full/3 opsrotaplus/1 logging/4")]
	[InlineData("logging/full/2 < core/1", "logging/1*+logging/2*+logging/3* opsrotaplus/1 logging/4")]
	public void Plan_Replay_PrefersAUsableFullScript(string full, string expected)
	{
		ArgumentNullException.ThrowIfNull(full);

		ScriptCatalog catalog = Load([.. _broken, full]);

		AssertPlan(catalog, "core=2", string.Empty, expected);
	}

	[Fact]
	public void Plan_Replay_TakesWhatItStillNeedsIntoItsGroup()
	{
		ScriptCatalog catalog = Load(
			"core/1", "core/2 ! logging/3", "logging/1", "logging/2 < nettiller/1", "logging/3 < core/2", "nettiller/1");

		AssertPlan(catalog, "core=2", "logging", "logging/1*+nettiller/1+logging/2*+logging/3*");
	}

	[Fact]
	public void Plan_Replay_KeepsSchemasThatDoNotNeedEachOtherApart()
	{
		ScriptCatalog catalog = Load(
			"core/1", "core/2 ! logging/2 ! workflow/2", "logging/1", "logging/2 < core/2", "workflow/1", "workflow/2 < core/2");

		AssertPlan(catalog, "core=2", string.Empty, "logging/1*+logging/2* workflow/1*+workflow/2*");
	}

	[Theory]
	// One replay needs the other, which then is whole in the same group.
	[InlineData(
		"core/1,core/2 ! logging/2 ! workflow/2,logging/1 < workflow/1,logging/2 < core/2,workflow/1,workflow/2 < core/2",
		"core=2",
		"logging/00001,logging/00002,workflow/00001,workflow/00002")]
	// A replayed script that breaks an installed schema takes its repair along.
	[InlineData(
		"core/1,core/2 ! logging/2,logging/1 ! workflow/2,logging/2 < core/2,workflow/1,workflow/2 < logging/1",
		"core=2,workflow=1",
		"logging/00001,logging/00002,workflow/00002")]
	public void Plan_Replay_FormsOneGroup(string scripts, string installed, string expected)
	{
		ArgumentNullException.ThrowIfNull(scripts);
		ArgumentNullException.ThrowIfNull(installed);
		ArgumentNullException.ThrowIfNull(expected);

		DeploymentPlan plan = Plan(Load(scripts.Split(',')), installed, string.Empty);

		Assert.Null(plan.Refusal);
		Assert.Equal(expected.Split(','), Assert.Single(plan.Groups).Select(static script => script.Id).Order(StringComparer.Ordinal));
	}

	[Fact]
	public void Plan_WithoutReplay_NamesTheOptionInTheRefusalAndTheNotice()
	{
		// Without opsrotaplus, which would need the schema and so be refused.
		ScriptCatalog catalog = Load(_broken[..^1]);

		DeploymentPlan bare = catalog.Plan(new Dictionary<string, int> { ["core"] = 2 }, []);
		DeploymentPlan named = catalog.Plan(new Dictionary<string, int> { ["core"] = 2 }, ["logging"]);

		Assert.Contains("--replay", Assert.Single(bare.Notices), StringComparison.Ordinal);
		Assert.NotNull(named.Refusal);
		Assert.Contains("--replay", named.Refusal, StringComparison.Ordinal);
		Assert.Empty(bare.Replayed);
	}

	[Theory]
	[InlineData("core=2", true)]
	[InlineData("core=2,logging=1", false)]
	public void Plan_Refusal_MentionsAFullScriptOnlyForASchemaThatIsNotInstalled(string installed, bool mentioned)
	{
		ArgumentNullException.ThrowIfNull(installed);

		DeploymentPlan plan = Load(_broken).Plan(
			installed.Split(',').Select(static item => item.Split('=')).ToDictionary(static item => item[0], static item => int.Parse(item[1], CultureInfo.InvariantCulture)),
			["logging"]);

		Assert.NotNull(plan.Refusal);
		Assert.Contains("--replay", plan.Refusal, StringComparison.Ordinal);
		Assert.Equal(mentioned, plan.Refusal.Contains("full-install", StringComparison.Ordinal));
	}

	private static void AssertPlan(ScriptCatalog catalog, string installed, string selected, string expected)
	{
		ArgumentNullException.ThrowIfNull(catalog);

		DeploymentPlan plan = Plan(catalog, installed, selected);

		Assert.Null(plan.Refusal);
		Assert.Empty(plan.Notices);
		Assert.Equal(expected, string.Join(
			' ',
			plan.Groups.Select(group => string.Join('+', group.Select(script => string.Create(
				CultureInfo.InvariantCulture,
				$"{script.Schema}/{(script.Full ? "full/" : string.Empty)}{script.Number}{(plan.Replayed.Contains(script.Id) ? "*" : string.Empty)}"))))));
	}

	private static ScriptCatalog Load(params string[] scripts) => ScriptCatalog.Load(ScriptList.Of(scripts));

	private static DeploymentPlan Plan(ScriptCatalog catalog, string installed, string selected) => catalog.Plan(
		installed.Split(',', StringSplitOptions.RemoveEmptyEntries)
			.Select(static item => item.Split('='))
			.ToDictionary(static item => item[0], static item => int.Parse(item[1], CultureInfo.InvariantCulture)),
		selected.Split(',', StringSplitOptions.RemoveEmptyEntries),
		replay: true);
}
