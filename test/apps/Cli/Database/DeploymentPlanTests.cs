// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of the order of single scripts. Planning is a function of the declarations, the installed versions and the selected
/// schemas, so none of them needs a database. The groups are written as <c>schema/n</c>, the scripts of a group joined by
/// <c>+</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeploymentPlanTests
{
	// The example of the owner of the rule: the second core script breaks logging, which its second script repairs, and
	// opsrotaplus needs the second core script.
	private static readonly ScriptCatalog _broken = ScriptCatalog.Load(ScriptList.Of(
		"core/1",
		"core/2 ! logging/2",
		"logging/1 < core/1",
		"logging/2 < core/2",
		"opsrotaplus/1 < core/2"));

	// Installed versions are written as "core=1,logging=1"; an empty selection is every schema.
	[Theory]
	[InlineData("", "", "core/1 logging/1 core/2+logging/2 opsrotaplus/1")]
	[InlineData("core=1", "", "logging/1 core/2+logging/2 opsrotaplus/1")]
	[InlineData("core=1,logging=1", "", "core/2+logging/2 opsrotaplus/1")]
	[InlineData("core=2,logging=2", "", "opsrotaplus/1")]
	[InlineData("core=2,logging=2,opsrotaplus=1", "", "")]
	// An installed schema that the plan breaks is repaired although it is not selected.
	[InlineData("core=1,logging=1", "opsrotaplus", "core/2+logging/2 opsrotaplus/1")]
	[InlineData("core=1,logging=1", "core", "core/2+logging/2")]
	// A schema that is neither installed nor planned is not repaired.
	[InlineData("", "opsrotaplus", "core/1 core/2 opsrotaplus/1")]
	[InlineData("", "logging", "core/1 logging/1 core/2+logging/2")]
	// The database already has the breaking script and not its repair, as after psql runs that stopped between them.
	[InlineData("core=2,logging=1", "core", "logging/2")]
	[InlineData("core=2", "opsrotaplus", "opsrotaplus/1")]
	public void Plan_Break_OrdersAndGroups(string installed, string selected, string expected)
	{
		ArgumentNullException.ThrowIfNull(installed);
		ArgumentNullException.ThrowIfNull(selected);

		DeploymentPlan plan = Plan(_broken, installed, selected);

		Assert.Null(plan.Refusal);
		Assert.Equal(expected, Text(plan));
	}

	[Theory]
	[InlineData("core=2", "logging")]
	[InlineData("core=2", "logging,opsrotaplus")]
	[InlineData("core=2,opsrotaplus=1", "logging")]
	public void Plan_SchemaThatHadToRunBeforeAnAppliedBreak_IsRefused(string installed, string selected)
	{
		ArgumentNullException.ThrowIfNull(installed);
		ArgumentNullException.ThrowIfNull(selected);

		DeploymentPlan plan = Plan(_broken, installed, selected);

		Assert.Empty(plan.Groups);
		Assert.NotNull(plan.Refusal);
		Assert.Contains("core/00002", plan.Refusal, StringComparison.Ordinal);
		Assert.Contains("logging/00001", plan.Refusal, StringComparison.Ordinal);
	}

	// A bare run goes on without a schema that can no longer be added.
	[Fact]
	public void Plan_EverySchemaWithOnePastABreak_LeavesItOutWithANotice()
	{
		DeploymentPlan plan = Plan(_broken, "core=2", string.Empty);

		Assert.Null(plan.Refusal);
		Assert.Equal("opsrotaplus/1", Text(plan));
		string notice = Assert.Single(plan.Notices);
		Assert.Contains("'logging'", notice, StringComparison.Ordinal);
		Assert.Contains("core/00002", notice, StringComparison.Ordinal);
		Assert.Empty(Plan(_broken, "core=2", "opsrotaplus").Notices);
		Assert.Empty(Plan(_broken, string.Empty, string.Empty).Notices);
	}

	// A bare run refuses as well when the plan needs the schema, or the schema is installed and too far behind.
	[Theory]
	[InlineData("core=2", "core/1,core/2 ! logging/2,logging/1 < core/1,logging/2 < core/2,workflow/1 < logging/1")]
	[InlineData("core=2,logging=1", "core/1,core/2 ! logging/3,logging/1 < core/1,logging/2,logging/3 < core/2")]
	public void Plan_EverySchema_IsStillRefused(string installed, string scripts)
	{
		ArgumentNullException.ThrowIfNull(installed);
		ArgumentNullException.ThrowIfNull(scripts);

		DeploymentPlan plan = Plan(ScriptCatalog.Load(ScriptList.Of(scripts.Split(','))), installed, string.Empty);

		Assert.NotNull(plan.Refusal);
		Assert.Empty(plan.Groups);
	}

	[Theory]
	[InlineData("core=1,logging=1", "opsrotaplus", "logging/2")]
	[InlineData("core=2,logging=1", "core", "logging/2")]
	[InlineData("core=1,logging=1", "", "")]
	[InlineData("core=1,logging=1", "logging", "")]
	[InlineData("", "opsrotaplus", "")]
	public void Plan_RepairOfAnUnselectedSchema_IsMarkedAsForced(string installed, string selected, string expected)
	{
		ArgumentNullException.ThrowIfNull(installed);
		ArgumentNullException.ThrowIfNull(selected);
		ArgumentNullException.ThrowIfNull(expected);

		DeploymentPlan plan = Plan(_broken, installed, selected);

		Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(ScriptList.Id), plan.Forced.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void Plan_RepairThatNeedsMore_TakesItIntoTheGroup()
	{
		ScriptCatalog catalog = ScriptCatalog.Load(ScriptList.Of(
			"core/1",
			"core/2 ! logging/2",
			"logging/1 < core/1",
			"logging/2 < core/2 < workflow/1",
			"workflow/1 < core/2"));

		Assert.Equal("core/1 logging/1 core/2+workflow/1+logging/2", Text(Plan(catalog, string.Empty, string.Empty)));
	}

	[Fact]
	public void Plan_BreakInsideTheNeedOfARepair_JoinsTheGroup()
	{
		ScriptCatalog catalog = ScriptCatalog.Load(ScriptList.Of(
			"core/1",
			"core/2 ! logging/2",
			"logging/1 < core/1",
			"logging/2 < core/2 < workflow/2",
			"nettiller/1 < core/1",
			"nettiller/2 < workflow/2",
			"workflow/1 < core/1",
			"workflow/2 < core/2 ! nettiller/2"));

		Assert.Equal(
			"core/1 logging/1 nettiller/1 workflow/1 core/2+workflow/2+logging/2+nettiller/2",
			Text(Plan(catalog, string.Empty, string.Empty)));
	}

	// core/2 is ready after core/1, but the scripts of the schemas that depend on core go first.
	[Fact]
	public void Plan_ScriptThatAdvancesADependency_Waits()
	{
		ScriptCatalog catalog = ScriptCatalog.Load(ScriptList.Of("core/1", "core/2", "logging/1 < core/1", "workflow/1 < core/1"));

		Assert.Equal("core/1 logging/1 workflow/1 core/2", Text(Plan(catalog, string.Empty, string.Empty)));
	}

	[Fact]
	public void Plan_Selection_TakesWhatItRequiresAcrossSchemas()
	{
		// The names are chosen so that ordinal name order is the wrong order.
		ScriptCatalog catalog = ScriptCatalog.Load(ScriptList.Of("a/1 < m/2", "m/1 < z/1", "m/2", "m/3", "z/1", "b/1"));

		Assert.Equal("z/1 m/1 m/2 a/1", Text(Plan(catalog, string.Empty, "a")));
		Assert.Equal(["z", "m", "a"], catalog.RequiredSchemas(["a"]));
		Assert.Equal(3, catalog.LastNumber("m"));
		Assert.Equal(["a", "b", "m", "z"], catalog.Schemas);
	}

	[Theory]
	[InlineData("logging", "core/1 logging/1 logging/2 logging/3 logging/4 logging/5")]
	[InlineData("core", "core/1")]
	[InlineData("workflow,nettiller", "core/1 nettiller/1 nettiller/2 workflow/1 workflow/2 workflow/3 workflow/4 workflow/5 workflow/6 workflow/7 workflow/8 workflow/9 workflow/10 workflow/11 workflow/12 workflow/13")]
	[InlineData("", "core/1 connections/1 dashboards/1 logging/1 logging/2 logging/3 logging/4 logging/5 nettiller/1 nettiller/2 opsrotaplus/1 opsrotaplus/2 opsrotaplus/3 opsrotaplus/4 workflow/1 workflow/2 workflow/3 workflow/4 workflow/5 workflow/6 workflow/7 workflow/8 workflow/9 workflow/10 workflow/11 workflow/12 workflow/13")]
	public void Plan_BuiltInScripts_RunsCoreFirst(string selected, string expected)
	{
		ArgumentNullException.ThrowIfNull(selected);

		ScriptCatalog catalog = ScriptCatalog.Load(new EmbeddedScriptSource());

		Assert.Equal(expected, Text(Plan(catalog, string.Empty, selected)));
	}

	[Fact]
	public void Plan_UnknownSchema_Fails()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Plan(_broken, string.Empty, "core,nope"));

		Assert.Contains("'nope'", exception.Message, StringComparison.Ordinal);
		Assert.Throws<ArgumentException>(() => _broken.RequiredSchemas(["nope"]));
	}

	private static DeploymentPlan Plan(ScriptCatalog catalog, string installed, string selected) => catalog.Plan(
		installed.Split(',', StringSplitOptions.RemoveEmptyEntries)
			.Select(static item => item.Split('='))
			.ToDictionary(static item => item[0], static item => int.Parse(item[1], CultureInfo.InvariantCulture)),
		selected.Split(',', StringSplitOptions.RemoveEmptyEntries));

	private static string Text(DeploymentPlan plan) => string.Join(
		' ',
		plan.Groups.Select(static group => string.Join('+', group.Select(static script => string.Create(CultureInfo.InvariantCulture, $"{script.Schema}/{script.Number}")))));
}
