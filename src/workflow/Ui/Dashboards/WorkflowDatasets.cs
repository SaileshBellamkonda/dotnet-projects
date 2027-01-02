// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>The datasets of the source: what each shows, what it filters by and who may use it.</summary>
internal static class WorkflowDatasets
{
	public const string BY_STATUS = "instances.byStatus";
	public const string TREND = "instances.trend";
	public const string LIST = "instances.list";
	public const string RUNS = "runs.recent";
	public const string WORKERS = "workers";

	public const string NAME = "name";
	public const string STATUS = "status";
	public const string TAG = "tag";

	public const int MAXIMUM_ROWS = 50;
	public const int MAXIMUM_BUCKETS = 500;

	public static IReadOnlyList<string> Statuses { get; } = ["Pending", "Running", "Suspended", "Completed", "Failed", "Canceled", "Terminated", "ContinuedAsNew"];

	public static IReadOnlyList<string> OpenStatuses { get; } = ["Pending", "Running", "Suspended"];

	private static readonly TimeSpan _aggregateRefresh = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _rowRefresh = TimeSpan.FromSeconds(60);

	private static readonly DataFilterDescriptor _namePrefix = new() { Field = NAME, Title = "Workflow name", Operators = [DataFilterOperator.StartsWith] };
	private static readonly DataFilterDescriptor _status = new() { Field = STATUS, Title = "Status", Operators = [DataFilterOperator.In, DataFilterOperator.Equals], AllowedValues = Statuses };
	private static readonly DataFilterDescriptor _tag = new() { Field = TAG, Title = "Tag (key:value)", Operators = [DataFilterOperator.Equals] };

	private static readonly (DatasetDescriptor Dataset, string[] Grants)[] _datasets =
	[
		(
			new()
			{
				Id = BY_STATUS,
				Title = "Instances by status",
				Shape = DataShape.Categories,
				Fields = [Text(STATUS, "Status"), Number("count", "Instances")],
				Filters = [_namePrefix, _status, _tag],
				Measures = ["count"],
				MaximumRows = 8,
				MinimumRefreshInterval = _aggregateRefresh,
			},
			[WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiFeatureNames.WORKFLOW_QUERY]),
		(
			new()
			{
				Id = TREND,
				Title = "Created and finished over time",
				Shape = DataShape.Series,
				Fields = [Instant("time", "Time", DataFieldRole.Time), Number("created", "Created"), Number("completed", "Completed"), Number("failed", "Failed"), Number("canceled", "Canceled"), Number("terminated", "Terminated")],
				Filters = [_namePrefix, _tag],
				Measures = ["created", "completed", "failed", "canceled", "terminated"],
				MaximumRows = MAXIMUM_BUCKETS,
				MinimumRefreshInterval = _aggregateRefresh,
			},
			[WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiFeatureNames.WORKFLOW_TREND]),
		(
			new()
			{
				Id = LIST,
				Title = "Instances",
				Shape = DataShape.Table,
				Fields = [Text("instanceId", "Instance"), Text(NAME, "Workflow"), Text("version", "Version"), Text(STATUS, "Status"), Instant("created", "Created"), Instant("updated", "Updated"), Instant("completed", "Completed"), Duration("duration", "Duration"), Text("parentInstanceId", "Parent")],
				Filters = [_namePrefix, _status, _tag],
				MaximumRows = MAXIMUM_ROWS,
				MinimumRefreshInterval = _rowRefresh,
			},
			[WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiFeatureNames.WORKFLOW_QUERY]),
		(
			new()
			{
				Id = RUNS,
				Title = "Recent runs of one workflow",
				Shape = DataShape.Table,
				Fields = [Text("instanceId", "Instance"), Text("version", "Version"), Text(STATUS, "Status"), Instant("created", "Created"), Instant("completed", "Completed"), Duration("duration", "Duration")],
				Filters = [new() { Field = NAME, Title = "Workflow name", Operators = [DataFilterOperator.Equals], IsRequired = true }],
				MaximumRows = MAXIMUM_ROWS,
				MinimumRefreshInterval = _rowRefresh,
			},
			[WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiPolicyNames.WORKFLOWS_READ, WorkflowApiFeatureNames.WORKFLOW_RUNS]),
		(
			new()
			{
				Id = WORKERS,
				Title = "Workers",
				Shape = DataShape.Table,
				Fields = [Text("workerId", "Worker"), Instant("registered", "Registered"), Instant("lastHeartbeat", "Last heartbeat"), new() { Name = "stale", Title = "Stale", Type = DataValueType.Boolean, Role = DataFieldRole.Dimension }, Number("definitions", "Definitions")],
				MaximumRows = MAXIMUM_ROWS,
				MinimumRefreshInterval = _rowRefresh,
			},
			[WorkflowApiPolicyNames.WORKERS_READ, WorkflowApiFeatureNames.WORKER_LIST]),
	];

	public static DatasetDescriptor? Find(string id) => Array.Find(_datasets, entry => string.Equals(entry.Dataset.Id, id, StringComparison.Ordinal)).Dataset;

	/// <summary>The datasets whose permissions and features the discovery document of a hub all reports.</summary>
	public static IReadOnlyList<DatasetDescriptor> For(EntrypointResponse hub)
	{
		bool Granted(string name) => hub.Authorized.GetValueOrDefault(name) || hub.Features.GetValueOrDefault(name);

		return [.. _datasets.Where(entry => entry.Grants.All(Granted)).Select(static entry => entry.Dataset)];
	}

	private static DataField Text(string name, string title) => new() { Name = name, Title = title, Type = DataValueType.Text, Role = DataFieldRole.Dimension };

	private static DataField Number(string name, string title) => new() { Name = name, Title = title, Type = DataValueType.Integer, Role = DataFieldRole.Measure };

	private static DataField Instant(string name, string title, DataFieldRole role = DataFieldRole.Dimension) => new() { Name = name, Title = title, Type = DataValueType.Instant, Role = role };

	private static DataField Duration(string name, string title) => new() { Name = name, Title = title, Type = DataValueType.Duration, Role = DataFieldRole.Measure };
}
