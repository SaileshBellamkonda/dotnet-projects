// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>The starter dashboards of the source, as definitions an engine reads like any import.</summary>
internal static class WorkflowTemplates
{
	private const string RESOURCE = "templates/workflow-overview.json";

	private static readonly string[] _datasets = [WorkflowDatasets.BY_STATUS, WorkflowDatasets.TREND, WorkflowDatasets.LIST, WorkflowDatasets.WORKERS];

	private static readonly Lazy<DataTemplate> _overview = new(static () => new DataTemplate("workflow-overview", "Workflow overview", Read()));

	/// <summary>The templates whose datasets are all offered.</summary>
	public static IReadOnlyList<DataTemplate> For(IReadOnlyList<DatasetDescriptor> offered)
		=> _datasets.All(id => offered.Any(dataset => dataset.Id == id)) ? [_overview.Value] : [];

	private static string Read()
	{
		using Stream stream = typeof(WorkflowTemplates).Assembly.GetManifestResourceStream(RESOURCE)
			?? throw new InvalidOperationException($"The template '{RESOURCE}' is not in the assembly.");
		using StreamReader reader = new(stream);

		return reader.ReadToEnd();
	}
}
