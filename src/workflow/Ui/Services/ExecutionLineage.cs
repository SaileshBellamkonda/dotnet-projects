// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>Reads from a history which executions the shown one carries history over from.</summary>
internal static class ExecutionLineage
{
	/// <summary>Gets the executions an execution was rewound or run again from.</summary>
	/// <param name="history">The history of the execution, in full or as a summary.</param>
	/// <returns>
	/// The ids, oldest first; empty for an execution that was neither, and for a history that does not say.
	/// </returns>
	/// <remarks>
	/// The start record names them. An execution that continued as new names none: it starts its history afresh.
	/// </remarks>
	public static IReadOnlyList<string> EarlierExecutionIds(IReadOnlyList<WorkflowHistoryEventResponse> history)
	{
		ArgumentNullException.ThrowIfNull(history);

		WorkflowHistoryEventResponse? started = history.FirstOrDefault(static row => string.Equals(row.EventType, "ExecutionStarted", StringComparison.Ordinal));

		return started?.Raw is { ValueKind: JsonValueKind.Object } record
			// A run again takes over the rewinds before it, and a rewind after it adds its own, so this order is by age.
			? [.. Read(record, "rerunFromExecutionIds").Concat(Read(record, "rewoundFromExecutionIds")).Distinct(StringComparer.Ordinal)]
			: [];
	}

	// A summary cuts a long list short and says so with an item that is no string.
	private static IEnumerable<string> Read(JsonElement record, string name)
		=> record.TryGetProperty(name, out JsonElement list) && list.ValueKind == JsonValueKind.Array
			? list.EnumerateArray().Where(static item => item.ValueKind == JsonValueKind.String).Select(static item => item.GetString()!)
			: [];
}
