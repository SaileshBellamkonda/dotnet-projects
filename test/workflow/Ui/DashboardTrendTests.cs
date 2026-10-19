// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the activity of the dashboard: shown only with its feature and permission, as charts and as a table.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardTrendTests : WorkflowUiTestContext
{
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void WithoutTheTrendFeatureOrPermission_NoActivityIsReadOrShown(bool offered, bool authorized)
	{
		OfferFeatures(
			offered ? [WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.WORKFLOW_TREND] : [WorkflowApiFeatureNames.WORKFLOW_QUERY],
			authorized ? [] : [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		Assert.Contains("counts:default", ApiClient.Calls);
		Assert.DoesNotContain("trend:default", ApiClient.Calls);
		Assert.DoesNotContain("Activity in the last 24 hours", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheActivity_IsShownAsChartsAndAsATable()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.WORKFLOW_TREND]);
		DateTimeOffset start = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);
		ApiClient.GetWorkflowTrendResponse = FakeWorkflowApiClient.Ok(new WorkflowTrendResponse
		{
			Buckets =
			[
				Bucket(start, created: 4, ("Completed", 3), ("Failed", 1)),
				Bucket(start.AddHours(1), created: 1, ("Completed", 2), ("Terminated", 5)),
			],
		});

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		Assert.Equal(
			["Created5", "Completed5", "Failed1", "Ended otherwise5"],
			cut.FindAll(".wf-trend figcaption").Select(static caption => string.Concat(caption.QuerySelectorAll("span:not(.wf-trend-key)").Select(static span => span.TextContent.Trim()))));
		string[] firstRow = [.. cut.FindAll(".wf-trend tbody tr")[0].QuerySelectorAll("td").Select(static cell => cell.TextContent.Trim())];
		Assert.Equal(["4", "3", "1", "0"], firstRow);
		Assert.Equal(2, cut.FindAll(".wf-trend tbody tr").Count);

		// One chart for each kind, named by its kind and range, all running to the same end, drawn with the local script.
		IReadOnlyList<IRenderedComponent<Lumeo.Chart>> charts = cut.FindComponents<Lumeo.Chart>();
		string[] names = [.. cut.FindAll(".wf-trend [role=img]").Select(static chart => chart.GetAttribute("aria-label")!)];
		Assert.Equal(["Created", "Completed", "Failed", "Ended otherwise"], names.Select(static name => name.Split(',')[0]));
		Assert.All(names, static name => Assert.Contains(", intervals starting ", name, StringComparison.Ordinal));
		Assert.All(charts, static chart => Assert.Equal("_content/GoldBull.Ui/vendor/echarts/echarts.min.js", chart.Instance.EChartsSource));
		JsonElement[] options = [.. charts.Select(static chart => JsonElement.Parse(chart.Instance.OptionJson!))];
		Assert.All(options, static option => Assert.Equal(0, option.GetProperty("yAxis").GetProperty("min").GetInt64()));
		Assert.All(options, static option => Assert.Equal(6, option.GetProperty("yAxis").GetProperty("max").GetInt64()));
		Assert.Equal(
			["[4,1]", "[3,2]", "[1,null]", "[null,5]"],
			options.Select(static option => option.GetProperty("series")[0].GetProperty("data").GetRawText()));
		Assert.All(cut.FindAll(".wf-trend-scale"), static scale => Assert.Equal("Scale 0 to 6", scale.TextContent.Trim()));

		(DateTimeOffset from, DateTimeOffset to, TimeSpan bucket) = ApiClient.LastTrendCall!.Value;
		Assert.Equal(TimeSpan.FromHours(1), bucket);
		Assert.Equal(TimeSpan.FromHours(24), to - from);
		Assert.Equal(0, from.Minute);
		Assert.InRange(to, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
	}

	[Fact]
	public void EachKind_IsDrawnInTheColourOfItsStatus()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.WORKFLOW_TREND]);
		ApiClient.GetWorkflowTrendResponse = FakeWorkflowApiClient.Ok(new WorkflowTrendResponse
		{
			Buckets = [Bucket(new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero), created: 1, ("Completed", 1), ("Failed", 1), ("Terminated", 1))],
		});

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		(string Kind, string Colour)[] colours =
		[
			("created", "--color-primary"),
			("completed", "--color-success"),
			("failed", "--color-destructive"),
			("other", "--color-warning"),
		];

		// A chart and the mark beside its title name the colour of their kind; the style sheet says which colour that is.
		Assert.Equal(
			colours.Select(static colour => $"var(--color-wf-trend-{colour.Kind})"),
			cut.FindComponents<Lumeo.Chart>().Select(static chart => JsonElement.Parse(chart.Instance.OptionJson!).GetProperty("color")[0].GetString()));
		Assert.Equal(
			colours.Select(static colour => $"wf-trend-key wf-trend-{colour.Kind}"),
			cut.FindAll(".wf-trend-key").Select(static key => key.ClassName));
		string styles = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "workflow-wwwroot", "workflow-ui.css"));
		Assert.All(colours, colour =>
		{
			Assert.Contains($"--color-wf-trend-{colour.Kind}: var({colour.Colour});", styles, StringComparison.Ordinal);
			Assert.Matches($@"\.wf-trend-{colour.Kind} \{{\s*background-color: var\(--color-wf-trend-{colour.Kind}\);", styles);
		});
	}

	[Fact]
	public void ADeploymentThatCannotCountTheActivity_SaysSo()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.WORKFLOW_TREND]);
		ApiClient.GetWorkflowTrendResponse = FakeWorkflowApiClient.Status<WorkflowTrendResponse>(HttpStatusCode.NotImplemented);

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		Assert.Contains("Feature not available", cut.Markup, StringComparison.Ordinal);
	}

	private static WorkflowTrendBucketResponse Bucket(DateTimeOffset start, long created, params (string Status, long Count)[] ended) => new()
	{
		Start = start,
		Created = created,
		CompletedByStatus = ended.ToDictionary(static entry => entry.Status, static entry => entry.Count, StringComparer.Ordinal),
	};
}
