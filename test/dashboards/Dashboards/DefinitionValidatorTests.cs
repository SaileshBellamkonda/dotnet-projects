// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Dashboards;

/// <summary>The cases of definition validation: limits, hostile input and the viewer's data catalog.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefinitionValidatorTests
{
	private readonly DefinitionValidator _validator = new();

	private IReadOnlyList<string> OfWidget(DashboardWidget widget)
		=> _validator.ValidateWidget(Fixtures.Definition(widget), widget, Fixtures.Catalog);

	/// <summary>A definition within every limit passes.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-003")]
	public void ValidDefinition_HasNoProblem()
	{
		Assert.Empty(_validator.Validate(Fixtures.Definition(Fixtures.Widget(filters: Fixtures.Filter("status", "in", "Failed")))));
		Assert.Empty(OfWidget(Fixtures.Widget(filters: Fixtures.Filter("status", "in", "Failed", "Running"))));
	}

	/// <summary>Names the source does not declare are refused.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-001")]
	public void UndeclaredNames_AreRefused()
	{
		Assert.Contains("dataset", Assert.Single(OfWidget(Fixtures.Widget(dataset: "secrets"))), StringComparison.Ordinal);
		Assert.Contains("field", Assert.Single(OfWidget(Fixtures.Widget(filters: Fixtures.Filter("input", "equals", "x")))), StringComparison.Ordinal);
		Assert.Contains("operator", Assert.Single(OfWidget(Fixtures.Widget(filters: Fixtures.Filter("name", "in", "x")))), StringComparison.Ordinal);
		Assert.Contains("operator", Assert.Single(OfWidget(Fixtures.Widget(filters: Fixtures.Filter("status", "regex", "x")))), StringComparison.Ordinal);

		DashboardWidget widget = Fixtures.Widget();
		Assert.Contains("group", Assert.Single(OfWidget(widget with { Data = widget.Data! with { GroupBy = ["name"] } })), StringComparison.Ordinal);
		Assert.Contains("measure", Assert.Single(OfWidget(widget with { Data = widget.Data! with { Measures = ["sum"] } })), StringComparison.Ordinal);
		Assert.Contains("sort", Assert.Single(OfWidget(widget with { Data = widget.Data! with { Sort = new() { Field = "cost" } } })), StringComparison.Ordinal);
	}

	/// <summary>Values follow the descriptor, and a required filter cannot be left out.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-002")]
	public void DisallowedValueOrMissingRequiredFilter_IsRefused()
	{
		Assert.NotEmpty(OfWidget(Fixtures.Widget(filters: Fixtures.Filter("status", "in", "Exploded"))));
		Assert.NotEmpty(OfWidget(Fixtures.Widget(filters: Fixtures.Filter("status", "equals", "Failed", "Running"))));
		Assert.NotEmpty(OfWidget(Fixtures.Widget(filters: Fixtures.Filter("status", "in"))));
		Assert.NotEmpty(OfWidget(Fixtures.Widget(dataset: "runs")));
		Assert.Empty(OfWidget(Fixtures.Widget(dataset: "runs", filters: Fixtures.Filter("name", "equals", "Order"))));
	}

	/// <summary>A range longer than the dataset allows is refused.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-006")]
	public void TimeRangeBeyondTheDataset_IsRefused()
	{
		DashboardWidget widget = Fixtures.Widget();
		DashboardDefinition definition = Fixtures.Definition(widget) with { TimeRange = new() { Last = "P31D" } };

		Assert.NotEmpty(_validator.ValidateWidget(definition, widget, Fixtures.Catalog));
		Assert.Empty(_validator.ValidateWidget(definition with { TimeRange = new() { Last = "P30D" } }, widget, Fixtures.Catalog));
	}

	/// <summary>A dashboard holds 24 widgets and no more.</summary>
	/// <param name="count">The number of widgets.</param>
	/// <param name="passes">Whether it passes.</param>
	[Theory]
	[Trait("Case", "TC-ENGINE-003")]
	[InlineData(24, true)]
	[InlineData(25, false)]
	public void WidgetCount_IsLimited(int count, bool passes)
	{
		DashboardDefinition definition = Fixtures.Definition([.. Enumerable.Range(0, count).Select(static index => Fixtures.Widget($"w{index}"))]);

		Assert.Equal(passes, _validator.Validate(definition).Count == 0);
	}

	/// <summary>A definition over 256 KiB is refused before it is read.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-004")]
	public void OversizedDefinition_IsRefusedBeforeItIsRead()
	{
		string json = "{" + new string(' ', 256 * 1024);

		Assert.Contains("256", Assert.Single(_validator.Parse(json, out DashboardDefinition? definition)), StringComparison.Ordinal);
		Assert.Null(definition);

		DashboardDefinition large = Fixtures.Definition(Fixtures.Widget() with { Options = new Dictionary<string, JsonElement> { ["x"] = JsonSerializer.SerializeToElement(new string('a', 256 * 1024)) } });
		Assert.NotEmpty(_validator.Validate(large));
	}

	/// <summary>The layout is bounded.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="passes">Whether it passes.</param>
	[Theory]
	[Trait("Case", "TC-ENGINE-005")]
	[InlineData(0, "small", false)]
	[InlineData(1, "small", true)]
	[InlineData(12, "large", true)]
	[InlineData(13, "large", false)]
	[InlineData(6, "huge", false)]
	public void Layout_IsBounded(int width, string height, bool passes)
		=> Assert.Equal(passes, _validator.Validate(Fixtures.Definition(Fixtures.Widget() with { Width = width, Height = height })).Count == 0);

	/// <summary>Widgets are told apart by their ids.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-005")]
	public void RepeatedWidgetId_IsRefused()
		=> Assert.NotEmpty(_validator.Validate(Fixtures.Definition(Fixtures.Widget(), Fixtures.Widget())));

	/// <summary>A kind of a later version passes and keeps its own options.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-007")]
	public void UnknownWidgetKind_Passes()
		=> Assert.Empty(_validator.Validate(Fixtures.Definition(Fixtures.Widget() with { Kind = "heatmap" })));

	/// <summary>Every bounded length, count and form is enforced, and a reason does not repeat the input.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-019")]
	public void HostileSizesAndForms_AreRefusedWithoutEchoingThem()
	{
		string hostile = "<img onerror=x>" + new string('a', 5000);
		DashboardWidget widget = Fixtures.Widget();
		DashboardDefinition valid = Fixtures.Definition(widget);
		DashboardDefinition[] damaged =
		[
			valid with { Title = string.Empty },
			valid with { Title = hostile },
			valid with { Description = hostile },
			valid with { SchemaVersion = 0 },
			valid with { RefreshSeconds = 5 },
			valid with { RefreshSeconds = -1 },
			valid with { TimeRange = new() { Last = hostile } },
			valid with { TimeRange = new() { Last = "-PT1H" } },
			Fixtures.Definition(widget with { Id = hostile }),
			Fixtures.Definition(widget with { Id = " " }),
			Fixtures.Definition(widget with { Kind = hostile }),
			Fixtures.Definition(widget with { Title = hostile }),
			Fixtures.Definition(widget with { Data = widget.Data! with { Source = hostile } }),
			Fixtures.Definition(widget with { Data = widget.Data! with { Dataset = hostile } }),
			Fixtures.Definition(widget with { Data = widget.Data! with { Scope = hostile } }),
			Fixtures.Definition(widget with { Data = widget.Data! with { Limit = 0 } }),
			Fixtures.Definition(widget with { Data = widget.Data! with { Bucket = "never" } }),
			Fixtures.Definition(widget with { Data = widget.Data! with { GroupBy = [.. Enumerable.Repeat("status", 9)] } }),
			Fixtures.Definition(Fixtures.Widget(filters: Fixtures.Filter("status", "in", hostile))),
			Fixtures.Definition(Fixtures.Widget(filters: Fixtures.Filter("status", "in", [.. Enumerable.Repeat("Failed", 51)]))),
			Fixtures.Definition(Fixtures.Widget(filters: [.. Enumerable.Repeat(Fixtures.Filter("status", "in", "Failed"), 21)])),
			Fixtures.Definition(new DashboardWidget { Id = "t", Kind = DashboardWidgetKinds.Text, Options = new Dictionary<string, JsonElement> { ["text"] = JsonSerializer.SerializeToElement(1) } }),
		];

		Assert.All(damaged, definition =>
		{
			IReadOnlyList<string> problems = _validator.Validate(definition);

			Assert.NotEmpty(problems);
			Assert.All(problems, static problem => Assert.DoesNotContain("<img", problem, StringComparison.Ordinal));
		});
	}

	/// <summary>Text that is no definition is refused with a reason.</summary>
	/// <param name="json">The text.</param>
	[Theory]
	[Trait("Case", "TC-ENGINE-019")]
	[InlineData("{")]
	[InlineData("null")]
	[InlineData("""{"schemaVersion":1,"title":"T","x":[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]}""")]
	public void BrokenOrDeepJson_IsRefused(string json)
	{
		Assert.NotEmpty(_validator.Parse(json, out DashboardDefinition? definition));
		Assert.Null(definition);
	}
}
