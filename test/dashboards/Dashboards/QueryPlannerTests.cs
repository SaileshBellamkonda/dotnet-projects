// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The cases of query planning.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class QueryPlannerTests
{
	private readonly QueryPlanner _planner = new(new DefinitionValidator());

	private QueryPlan Plan(DashboardDefinition definition, DateTimeOffset? now = null, string? scope = null)
		=> _planner.Plan(definition, Fixtures.CatalogFor, scope, now ?? Fixtures.Now);

	/// <summary>Widgets that ask the same thing share one query, however their filters are written.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-012")]
	public void EqualWidgets_ShareOneQuery()
	{
		QueryPlan plan = Plan(Fixtures.Definition(
			Fixtures.Widget("a", filters: [Fixtures.Filter("status", "in", "Running", "Failed"), Fixtures.Filter("name", "startsWith", "Order")]),
			Fixtures.Widget("b", filters: [Fixtures.Filter("name", "startsWith", "Order"), Fixtures.Filter("status", "in", "Failed", "Running", "Failed")]),
			Fixtures.Widget("c", filters: [Fixtures.Filter("name", "startsWith", "Other")])));

		Assert.Equal(2, plan.Queries.Count);
		Assert.Equal(["a", "b"], plan.Queries[0].WidgetIds);
		Assert.Equal(["c"], plan.Queries[1].WidgetIds);
	}

	/// <summary>Scope, time range and descriptor limits shape the query.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-006")]
	public void Limits_AreAppliedToTheQuery()
	{
		DashboardWidget widget = Fixtures.Widget();
		DashboardDefinition definition = Fixtures.Definition(widget with { Data = widget.Data! with { Limit = 5000 } }) with { RefreshSeconds = 30 };

		PlannedQuery query = Assert.Single(Plan(definition, scope: "orders").Queries);

		Assert.Equal(50, query.Query.Limit);
		Assert.Equal(TimeSpan.FromSeconds(60), query.RefreshInterval);
		Assert.Equal("orders", query.Query.Scope);
		Assert.Equal(TimeSpan.FromHours(24), query.Query.TimeRange!.To - query.Query.TimeRange.From);
		Assert.Equal(20, Assert.Single(Plan(Fixtures.Definition(Fixtures.Widget(dataset: "runs", filters: Fixtures.Filter("name", "equals", "x")))).Queries).Query.Limit);
	}

	/// <summary>A scope of the widget wins over the one the viewer picked.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-012")]
	public void WidgetScope_WinsOverThePick()
	{
		DashboardWidget widget = Fixtures.Widget();

		QueryPlan plan = Plan(Fixtures.Definition(widget with { Data = widget.Data! with { Scope = "fixed" } }), scope: "picked");

		Assert.Equal("fixed", Assert.Single(plan.Queries).Query.Scope);
	}

	/// <summary>Widgets without a query are left out, without complaint.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-007")]
	public void UnknownKindAndText_PlanNothing()
	{
		QueryPlan plan = Plan(Fixtures.Definition(
			Fixtures.Widget("a") with { Kind = "heatmap" },
			new DashboardWidget { Id = "b", Kind = DashboardWidgetKinds.Text }));

		Assert.Empty(plan.Queries);
		Assert.Empty(plan.Rejected);
	}

	/// <summary>A widget the viewer cannot run is refused on its own.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-020")]
	public void WidgetTheViewerCannotRun_IsRejectedAlone()
	{
		DashboardWidget elsewhere = Fixtures.Widget("c");

		QueryPlan plan = Plan(Fixtures.Definition(
			Fixtures.Widget("a"),
			Fixtures.Widget("b", dataset: "secrets"),
			elsewhere with { Data = elsewhere.Data! with { Source = "missing" } }));

		Assert.Equal(["a"], Assert.Single(plan.Queries).WidgetIds);
		Assert.Equal(["b", "c"], plan.Rejected.Keys.Order());
		Assert.All(plan.Rejected.Values, static reasons => Assert.NotEmpty(reasons));
	}

	/// <summary>Within one interval a relative range gives the same key; the next interval gives another.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-018")]
	public void RelativeRange_IsRoundedToTheInterval()
	{
		DashboardDefinition definition = Fixtures.Definition(Fixtures.Widget());

		PlannedQuery first = Assert.Single(Plan(definition, Fixtures.Now).Queries);
		PlannedQuery second = Assert.Single(Plan(definition, Fixtures.Now.AddSeconds(20)).Queries);
		PlannedQuery later = Assert.Single(Plan(definition, Fixtures.Now.AddSeconds(30)).Queries);

		Assert.Equal(first.Key, second.Key);
		Assert.NotEqual(first.Key, later.Key);
		Assert.Equal(0, first.Query.TimeRange!.To.Second);
	}
}
