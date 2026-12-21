// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of when a plan installs a schema with its full-install script. The notation is the one of
/// <see cref="DeploymentPlanTests"/>, with <c>schema/full/n</c> for a full script.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FullScriptPlanTests
{
	private static readonly ScriptCatalog _broken = Load(
		"core/1",
		"core/2 ! logging/2",
		"logging/1 < core/1",
		"logging/2 < core/2",
		"logging/3",
		"logging/full/2 < core/2",
		"opsrotaplus/1 < logging/1");

	[Theory]
	// A fresh database and one before the break keep the ordinary scripts.
	[InlineData("", "", "core/1 logging/1 core/2+logging/2 opsrotaplus/1 logging/3")]
	[InlineData("core=1", "", "logging/1 core/2+logging/2 opsrotaplus/1 logging/3")]
	// Past the break the full script installs the schema, meets requirements up to its number, and later scripts follow.
	[InlineData("core=2", "", "logging/full/2 opsrotaplus/1 logging/3")]
	[InlineData("core=2", "logging", "logging/full/2 logging/3")]
	[InlineData("core=2", "opsrotaplus", "logging/full/2 opsrotaplus/1")]
	// An installed schema is brought up as usual.
	[InlineData("core=2,logging=2", "", "opsrotaplus/1 logging/3")]
	public void Plan_BreakWithAFullScript_UsesItOnlyPastTheBreak(string installed, string selected, string expected) =>
		AssertPlan(_broken, installed, selected, expected);

	[Theory]
	[InlineData("core=2", "logging/full/4")]
	[InlineData("core=3", "logging/full/4")]
	public void Plan_SeveralFullScripts_TakesTheHighestThatCoversEveryAppliedBreak(string installed, string expected)
	{
		ArgumentNullException.ThrowIfNull(installed);
		ScriptCatalog catalog = Load(
			"core/1", "core/2 ! logging/2", "core/3 ! logging/4",
			"logging/1", "logging/2 < core/2", "logging/3", "logging/4 < core/3",
			"logging/full/2 < core/2", "logging/full/3 < core/2", "logging/full/4 < core/3");

		DeploymentPlan plan = Plan(catalog, installed, "logging");

		// At core 2 the full script of version 4 needs the third core script, which runs first.
		Assert.Null(plan.Refusal);
		Assert.Equal(installed == "core=2" ? "core/3 " + expected : expected, Text(plan));
	}

	[Fact]
	public void Plan_NoFullScriptCoversTheLatestBreak_LeavesTheSchemaClosed()
	{
		ScriptCatalog catalog = Load(
			"core/1", "core/2 ! logging/2", "core/3 ! logging/4",
			"logging/1", "logging/2 < core/2", "logging/3", "logging/4 < core/3",
			"logging/full/3 < core/2");

		DeploymentPlan bare = Plan(catalog, "core=3", string.Empty);

		Assert.Null(bare.Refusal);
		Assert.Empty(bare.Groups);
		Assert.Contains("'logging'", Assert.Single(bare.Notices), StringComparison.Ordinal);
		Assert.NotNull(Plan(catalog, "core=3", "logging").Refusal);
	}

	// The full script stands for the scripts below its number, so what they break is repaired with it.
	[Theory]
	[InlineData("core=2,workflow=1", "", "logging/full/3+workflow/2")]
	[InlineData("core=2,workflow=1", "logging", "logging/full/3+workflow/2")]
	[InlineData("core=2", "", "workflow/1 logging/full/3+workflow/2")]
	[InlineData("core=2", "logging", "logging/full/3")]
	public void Plan_FullScriptPastABreakOfAnotherSchema_RepairsItInTheSameGroup(string installed, string selected, string expected) =>
		AssertPlan(
			Load(
				"core/1", "core/2 ! logging/2", "logging/1", "logging/2 < core/2", "logging/3 ! workflow/2",
				"workflow/1", "workflow/2 < logging/3", "logging/full/3 < core/2"),
			installed,
			selected,
			expected);

	private static void AssertPlan(ScriptCatalog catalog, string installed, string selected, string expected)
	{
		DeploymentPlan plan = Plan(catalog, installed, selected);

		Assert.Null(plan.Refusal);
		Assert.Empty(plan.Notices);
		Assert.Equal(expected, Text(plan));
	}

	private static ScriptCatalog Load(params string[] scripts) => ScriptCatalog.Load(ScriptList.Of(scripts));

	private static DeploymentPlan Plan(ScriptCatalog catalog, string installed, string selected) => catalog.Plan(
		installed.Split(',', StringSplitOptions.RemoveEmptyEntries)
			.Select(static item => item.Split('='))
			.ToDictionary(static item => item[0], static item => int.Parse(item[1], CultureInfo.InvariantCulture)),
		selected.Split(',', StringSplitOptions.RemoveEmptyEntries));

	private static string Text(DeploymentPlan plan) => string.Join(
		' ',
		plan.Groups.Select(static group => string.Join('+', group.Select(static script => string.Create(
			CultureInfo.InvariantCulture,
			$"{script.Schema}/{(script.Path.Contains("/full/", StringComparison.Ordinal) ? "full/" : string.Empty)}{script.Number}")))));
}
