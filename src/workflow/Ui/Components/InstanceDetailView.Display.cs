// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;
using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Components;

public partial class InstanceDetailView
{
	private List<UrlTab> RunTabs()
	{
		List<UrlTab> tabs =
		[
			new("graph", "Graph", RenderGraph()),
			new("overview", "Overview", RenderOverview()),
			new("timeline", "Timeline", RenderTimeline()),
			new("history", "History", RenderHistory()),
		];

		if (ShowsPending)
		{
			tabs.Add(new UrlTab("pending", "Waiting for", RenderPending()));
		}

		if (ShowsLogs)
		{
			tabs.Add(new UrlTab("logs", "Logs", RenderLogs()));
		}

		return tabs;
	}

	private Task RetryPendingAsync()
	{
		_pendingError = null;
		return ReadPendingAsync();
	}

	// The fragments of the tabs read the fields when they are drawn, so what a tab shows follows the page.
	private RenderFragment RenderGraph() => RenderRunView(GraphView());

	private RenderFragment RenderTimeline() => RenderRunView(TimelineView());

	private RenderFragment RenderHistory() => RenderRunView(HistoryView());

	// The execution deadline and every timer history has no end for. A finished run has none: the graph marks what it
	// left open as not recorded.
	private static List<(long Id, string Title, DateTimeOffset DueAt)> PendingTimers(RunGraph graph)
	{
		List<(long Id, string Title, DateTimeOffset DueAt)> timers = [];
		bool running = graph.Nodes.Any(static node => node is { Id: RunGraph.END_NODE_ID, State: RunGraphNodeState.Pending });

		if (running && graph.Nodes.FirstOrDefault(static node => node.Id == RunGraph.START_NODE_ID)?.Deadline is { IsExceeded: false } deadline)
		{
			timers.Add((RunGraph.START_NODE_ID, "Execution deadline", deadline.DueAt));
		}

		foreach (RunGraphNode node in graph.Nodes)
		{
			if (node is { Kind: RunGraphNodeKind.Timer or RunGraphNodeKind.EventWait, State: RunGraphNodeState.Waiting, DueAt: { } dueAt })
			{
				timers.Add((node.Id, node.Kind == RunGraphNodeKind.EventWait ? $"Time limit of event '{node.Name}'" : "Timer", dueAt));
			}
		}

		return timers;
	}

	// Read from the history of the selected execution, whose summary cuts long texts short; the end node has them whole.
	private RunGraphNode? FailedEnd
		=> _historyGraph?.Nodes.FirstOrDefault(static node => node is { Id: RunGraph.END_NODE_ID, State: RunGraphNodeState.Failed });

	private IEnumerable<RunGraphNode> FailedSteps()
		=> _graph?.Nodes
			.Where(static node => node.Id != RunGraph.END_NODE_ID && node.State == RunGraphNodeState.Failed)
			.TakeLast(FAILED_STEPS_LISTED) ?? [];

	private static string? FailureText(RunGraphFailure? failure)
	{
		if (failure is null)
		{
			return null;
		}

		string?[] parts = [failure.ErrorType, failure.ErrorMessage, failure.Reason];
		string text = string.Join(": ", parts.Where(static part => !string.IsNullOrWhiteSpace(part)));

		return text.Length == 0 ? failure.Details : text;
	}

	private static List<KeyValueItem> SummaryItems(WorkflowInstanceResponse instance) =>
	[
		new("Instance", instance.InstanceId) { Monospace = true },
		new("Status") { Content = RenderStatus(instance.Status) },
		new("Created") { Content = RenderInstant(instance.CreatedTime) },
		new("Last updated") { Content = RenderInstant(instance.LastUpdatedTime) },
	];

	private List<KeyValueItem> OverviewItems(WorkflowInstanceResponse execution)
	{
		List<KeyValueItem> items =
		[
			new("Workflow", execution.Name),
			new("Version", execution.Version),
			new("Execution id", execution.ExecutionId) { Monospace = true },
			new("Scheduled start") { Content = RenderInstant(execution.ScheduledStartTime) },
			new("Completed") { Content = RenderInstant(execution.CompletedTime) },
		];

		if (execution.ParentInstanceId is { } parent)
		{
			items.Add(new KeyValueItem("Parent instance", parent) { Content = RenderParent(parent, execution.ParentExecutionId) });
		}

		if (execution.ParentExecutionId is { } parentExecution)
		{
			items.Add(new KeyValueItem("Parent execution id", parentExecution) { Monospace = true });
		}

		return items;
	}

	// How long a finished instance took. One that can still change has no length yet.
	private static string? FinishedDuration(WorkflowInstanceResponse instance)
		=> WorkflowStatusText.IsTerminal(instance.Status)
			&& instance.CreatedTime is { } created
			&& (instance.CompletedTime ?? instance.LastUpdatedTime) is { } ended
				? RunGraphText.Duration(ended - created)
				: null;
}
