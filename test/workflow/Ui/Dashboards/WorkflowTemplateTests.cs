// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>The starter dashboard names only what the source offers. The engine's validation is checked where both are present.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class WorkflowTemplateTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-SOURCE-009")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheTemplate_NamesOnlyOfferedDatasetsFiltersAndValues()
	{
		using FakeApi api = new FakeApi().Hub("orders");
		DataCatalog catalog = await api.CreateSource().GetCatalogAsync("orders", Token).ConfigureAwait(true);

		DataTemplate template = Assert.Single(catalog.Templates);
		using JsonDocument definition = JsonDocument.Parse(template.Definition);

		Assert.Equal(1, definition.RootElement.GetProperty("schemaVersion").GetInt32());
		JsonElement widgets = definition.RootElement.GetProperty("widgets");
		Assert.NotEqual(0, widgets.GetArrayLength());
		Assert.Equal(widgets.GetArrayLength(), widgets.EnumerateArray().Select(static widget => widget.GetProperty("id").GetString()).Distinct().Count());

		foreach (JsonElement data in widgets.EnumerateArray().Select(static widget => widget.GetProperty("data")))
		{
			Assert.Equal("workflow", data.GetProperty("source").GetString());
			Assert.False(data.TryGetProperty("scope", out _), "The viewer picks the hub.");
			DatasetDescriptor dataset = Assert.Single(catalog.Datasets, item => item.Id == data.GetProperty("dataset").GetString());

			foreach (JsonElement filter in data.TryGetProperty("filters", out JsonElement filters) ? filters.EnumerateArray().ToArray() : [])
			{
				DataFilterDescriptor offered = Assert.Single(dataset.Filters, item => item.Field == filter.GetProperty("field").GetString());
				Assert.Contains(offered.Operators, operation => string.Equals(operation.ToString(), filter.GetProperty("operator").GetString(), StringComparison.OrdinalIgnoreCase));
				Assert.All(filter.GetProperty("values").EnumerateArray(), value => Assert.Contains(value.GetString(), offered.AllowedValues));
			}
		}
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-009")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhereOneOfItsDatasetsIsMissing_TheTemplateIsNotOffered()
	{
		using FakeApi api = new FakeApi().Hub("orders", features: [WorkflowApiFeatureNames.WORKFLOW_QUERY]);

		Assert.Empty((await api.CreateSource().GetCatalogAsync("orders", Token).ConfigureAwait(true)).Templates);
	}
}
