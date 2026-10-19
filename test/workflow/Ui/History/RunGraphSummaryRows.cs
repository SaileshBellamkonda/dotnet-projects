// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>
/// Turns the rows of <see cref="RunGraphFixtures"/> into what a summary read returns: the payload leaves <c>Raw</c> and
/// comes as a preview and a size.
/// </summary>
internal static class RunGraphSummaryRows
{
	public static IReadOnlyList<WorkflowHistoryEventResponse> Of(IReadOnlyList<WorkflowHistoryEventResponse> full)
		=> [.. full.Select(Abridge)];

	private static WorkflowHistoryEventResponse Abridge(WorkflowHistoryEventResponse row)
	{
		JsonObject raw = JsonNode.Parse(row.Raw.GetValueOrDefault().GetRawText())!.AsObject();
		string? payload = null;
		foreach (string name in (string[])["input", "result"])
		{
			if (raw.Remove(name, out JsonNode? value) && value is not null)
			{
				payload = value.GetValue<string>();
			}
		}

		using JsonDocument abridged = JsonDocument.Parse(raw.ToJsonString());

		return row with
		{
			Raw = abridged.RootElement.Clone(),
			PayloadPreview = payload,
			PayloadSize = payload is null ? null : Encoding.UTF8.GetByteCount(payload),
		};
	}
}
