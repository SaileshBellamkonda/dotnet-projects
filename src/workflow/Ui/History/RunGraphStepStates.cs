// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Adds to a <see cref="RunGraph"/> what the step queue says about the steps history only calls scheduled.</summary>
/// <remarks>
/// History records that a step was scheduled, not whether a worker has it. The API reads that from the step queue
/// (<c>pending/steps</c>), and only a step that is <see cref="RunGraphNodeState.Scheduled"/> in the graph takes it.
/// Without an answer the graph stays as history has it.
/// </remarks>
public static class RunGraphStepStates
{
	/// <summary>Marks the scheduled steps of a graph as queued, waiting for a limit or running.</summary>
	/// <param name="graph">The graph, as <see cref="RunGraphBuilder"/> built it for the execution the queue was read for.</param>
	/// <param name="steps">
	/// The steps the queue holds, or <see langword="null"/> when that is not known. A step is matched by its task id and
	/// its name.
	/// </param>
	/// <returns>
	/// The graph with those steps <see cref="RunGraphNodeState.Queued"/>, <see cref="RunGraphNodeState.Waiting"/> or
	/// <see cref="RunGraphNodeState.Running"/>, or <paramref name="graph"/> itself when nothing in it changes.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="graph"/> is <see langword="null"/>.</exception>
	public static RunGraph Apply(RunGraph graph, IReadOnlyList<WorkflowPendingStepResponse>? steps)
	{
		ArgumentNullException.ThrowIfNull(graph);

		if (steps is null || steps.Count == 0)
		{
			return graph;
		}

		Dictionary<int, WorkflowPendingStepResponse> queue = new(steps.Count);
		foreach (WorkflowPendingStepResponse step in steps)
		{
			queue[step.TaskId] = step;
		}

		bool changed = false;
		List<RunGraphNode> nodes = new(graph.Nodes.Count);
		foreach (RunGraphNode node in graph.Nodes)
		{
			RunGraphNodeState state = StateOf(node, queue);
			changed |= state != node.State;
			nodes.Add(state == node.State ? node : node with { State = state });
		}

		return changed ? graph with { Nodes = nodes } : graph;
	}

	private static RunGraphNodeState StateOf(RunGraphNode node, Dictionary<int, WorkflowPendingStepResponse> queue)
		=> node is { Kind: RunGraphNodeKind.Step, State: RunGraphNodeState.Scheduled, TaskId: { } taskId }
			&& queue.TryGetValue(taskId, out WorkflowPendingStepResponse? step)
			&& string.Equals(step.Name, node.Name, StringComparison.Ordinal)
				? step.State switch
				{
					"Queued" => RunGraphNodeState.Queued,
					"Running" => RunGraphNodeState.Running,
					"Waiting" => RunGraphNodeState.Waiting,
					_ => node.State,
				}
				: node.State;
}
