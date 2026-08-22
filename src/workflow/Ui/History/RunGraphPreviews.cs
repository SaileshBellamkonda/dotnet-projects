// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Collects the input and output previews of the nodes of a <see cref="RunGraph"/>.</summary>
/// <remarks>
/// A summary read of the history carries a preview and a size instead of each payload, and that is what is used here.
/// A history read in full carries the payloads themselves, which the graph already holds, and they are cut to
/// <see cref="PREVIEW_LENGTH"/> characters.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class RunGraphPreviews
{
	/// <summary>The most characters of a whole payload a preview keeps.</summary>
	public const int PREVIEW_LENGTH = 256;

	// The records whose payload is what the work was given. The payload of every other record is what came back.
	private static readonly FrozenSet<string> _inputRecords = FrozenSet.Create(
		StringComparer.Ordinal,
		"ExecutionStarted", "StepScheduled", "SubWorkflowCreated", "EntityCallScheduled");

	/// <summary>Collects the previews.</summary>
	/// <param name="graph">The graph built from <paramref name="history"/>.</param>
	/// <param name="history">The history, normally read as a summary.</param>
	/// <param name="instanceInput">The input of the execution, for a start node history says nothing about.</param>
	/// <param name="instanceOutput">
	/// The output of the execution, for an end node history says nothing about. For a continued-as-new node it is the
	/// output shown: the input of the execution that took over.
	/// </param>
	/// <returns>The previews keyed by <see cref="RunGraphNode.Id"/>; a node with neither an input nor an output has none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="graph"/> or <paramref name="history"/> is <see langword="null"/>.</exception>
	public static IReadOnlyDictionary<long, RunGraphNodePreview> Build(
		RunGraph graph,
		IReadOnlyList<WorkflowHistoryEventResponse> history,
		string? instanceInput = null,
		string? instanceOutput = null)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(history);

		Dictionary<long, WorkflowHistoryEventResponse> rows = new(history.Count);
		foreach (WorkflowHistoryEventResponse row in history)
		{
			rows[row.SequenceNumber] = row;
		}

		Dictionary<long, RunGraphNodePreview> previews = new(graph.Nodes.Count);
		foreach (RunGraphNode node in graph.Nodes)
		{
			RunGraphPayloadSummary? input = OfRow(rows, node.SequenceNumber, input: true);
			RunGraphPayloadSummary? output = OfRow(rows, node.OutcomeSequenceNumber, input: false);

			// The execution's own record comes before what the graph read: a history state holds a cut copy in a summary.
			input ??= (node.Id == RunGraph.START_NODE_ID ? OfText(instanceInput) : null) ?? OfText(node.Input);
			output = node.Kind == RunGraphNodeKind.ContinuedAsNew
				? OfText(instanceOutput)
				: output ?? (node.Id == RunGraph.END_NODE_ID ? OfText(instanceOutput) : null) ?? OfText(node.Output);

			if (input is not null || output is not null)
			{
				previews[node.Id] = new RunGraphNodePreview { Input = input, Output = output };
			}
		}

		return previews;
	}

	private static RunGraphPayloadSummary? OfRow(Dictionary<long, WorkflowHistoryEventResponse> rows, long? sequenceNumber, bool input)
		=> sequenceNumber is { } number
			&& rows.TryGetValue(number, out WorkflowHistoryEventResponse? row)
			&& row.PayloadPreview is { } preview
			&& _inputRecords.Contains(row.EventType ?? string.Empty) == input
				? new RunGraphPayloadSummary { Preview = preview, Size = row.PayloadSize }
				: null;

	private static RunGraphPayloadSummary? OfText(string? payload)
	{
		if (payload is null)
		{
			return null;
		}

		string preview = payload;
		if (payload.Length > PREVIEW_LENGTH)
		{
			// Never half of a surrogate pair.
			preview = payload[..(char.IsHighSurrogate(payload[PREVIEW_LENGTH - 1]) ? PREVIEW_LENGTH - 1 : PREVIEW_LENGTH)];
		}

		return new RunGraphPayloadSummary { Preview = preview, Size = Encoding.UTF8.GetByteCount(payload) };
	}
}
