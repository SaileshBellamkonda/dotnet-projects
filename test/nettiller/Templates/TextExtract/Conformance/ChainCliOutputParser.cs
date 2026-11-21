// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Presents the structured chain of a host as an <see cref="ICliOutputParser"/> for one platform name, so that the fixture runner can replay a recorded device output through the platforms that NetTiller asks for a
/// device type (the template platform and its fallbacks) instead of through the platform of the fixture folder.
/// </summary>
/// <param name="chain">The chain of a host that registered the templates of the vendors.</param>
/// <param name="devicePlatform">The template platform of the device type, which the chain is asked for whatever platform the caller passes.</param>
internal sealed class ChainCliOutputParser(StructuredOutputParserChain chain, string devicePlatform) : ICliOutputParser
{
	/// <inheritdoc/>
	/// <remarks>The <paramref name="platform"/> of the caller (the folder of the fixture) is not used: the chain is asked for the platform of the device type.</remarks>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		StructuredParseOutcome outcome = chain.TryParse(devicePlatform, command, rawOutput, hostname, templateName, TestContext.Current.CancellationToken);
		return outcome.Status switch
		{
			StructuredParseStatus.Parsed => new ParseOutcome(ParseStatus.Parsed, ToRecords(outcome.Node!)),
			StructuredParseStatus.NotFound => new ParseOutcome(ParseStatus.TemplateNotFound, [], outcome.Message),
			_ => new ParseOutcome(ParseStatus.Failed, [], outcome.Message),
		};
	}

	private static ParsedRecord[] ToRecords(JsonNode document)
	{
		JsonArray rows = document.AsArray();
		ParsedRecord[] records = new ParsedRecord[rows.Count];
		for (int i = 0; i < records.Length; i++)
		{
			Dictionary<string, string> values = new(StringComparer.Ordinal);
			Dictionary<string, IReadOnlyList<string>> lists = new(StringComparer.Ordinal);
			foreach (KeyValuePair<string, JsonNode?> cell in rows[i]!.AsObject())
			{
				if (cell.Value is JsonArray items)
				{
					lists[cell.Key] = [.. items.Select(static item => item!.GetValue<string>())];
				}
				else
				{
					values[cell.Key] = cell.Value!.GetValue<string>();
				}
			}

			records[i] = new ParsedRecord(values, lists);
		}

		return records;
	}
}
