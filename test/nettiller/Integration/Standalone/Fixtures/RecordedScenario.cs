// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>One parsed record of a command result: the single values and the list values, by column name.</summary>
/// <param name="Values">The single values.</param>
/// <param name="Lists">The list values.</param>
internal sealed record RecordedRecord(IReadOnlyDictionary<string, string> Values, IReadOnlyDictionary<string, IReadOnlyList<string>> Lists);

/// <summary>What one command of a scenario returned: the part of a command result that does not depend on the clock.</summary>
/// <param name="Command">The command.</param>
/// <param name="Output">The output of the command, as the session cleaned it.</param>
/// <param name="Prompt">The prompt that ended the output.</param>
/// <param name="Failed">Whether the session judged the command to have failed.</param>
/// <param name="FailureMatch">The text that made it fail, or <see langword="null"/>.</param>
/// <param name="Parsed">The parsed records, or <see langword="null"/> when the command was not parsed or nothing was parsed.</param>
/// <param name="ParseError">The reason that the output was not parsed, or <see langword="null"/>.</param>
internal sealed record RecordedResult(string Command, string Output, string? Prompt, bool Failed, string? FailureMatch, IReadOnlyList<RecordedRecord>? Parsed, string? ParseError);

/// <summary>
/// The scenario of a platform, run on one session: the commands of <see cref="RecordedPlatform.Commands"/> in order, parsed where the command names a template. The live run and the replay of its fixture run the same code, and the results are written as one line
/// of JSON for each command, so the two can be compared as text.
/// </summary>
internal static class RecordedScenario
{
	/// <summary>Runs the commands of a platform on a session.</summary>
	/// <param name="session">The session, open on the device (or on the replay of its recording).</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The results, one for each command.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="platform"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A command that names a template returned no parsed record.</exception>
	public static async Task<IReadOnlyList<RecordedResult>> RunAsync(DeviceSession session, RecordedPlatform platform, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(platform);

		List<RecordedResult> results = [];
		foreach (RecordedCommand step in platform.Commands)
		{
			CommandOptions? options = step.Template is null ? null : new CommandOptions { ParseOutput = true, TemplateName = step.Template };
			CommandResult result = await session.SendCommandAsync(step.Command, options, cancellationToken).ConfigureAwait(false);
			if (step.Template is not null && (result.Parsed is null || result.Parsed.Count == 0))
			{
				throw new InvalidOperationException($"The template {step.Template} parsed no record of the output of the command '{step.Command}' on {platform.Name} (parse error: {result.ParseError ?? "none"}).");
			}

			results.Add(new RecordedResult(
				result.Command,
				result.Output,
				result.Prompt,
				result.Failed,
				result.FailureMatch,
				result.Parsed?.Select(static record => new RecordedRecord(record.Values, record.ListValues)).ToArray(),
				result.ParseError));
		}

		return results;
	}

	/// <summary>Takes the secrets and the host-specific text out of the results of a live run, the way the recorder takes them out of the transcript.</summary>
	/// <param name="results">The results of the live run.</param>
	/// <param name="masker">The masker of the secrets of the login.</param>
	/// <param name="scrubber">The scrub rules.</param>
	/// <returns>The results with every text masked and scrubbed.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<RecordedResult> Scrub(IReadOnlyList<RecordedResult> results, SecretMasker masker, FixtureScrubber scrubber)
	{
		ArgumentNullException.ThrowIfNull(results);
		ArgumentNullException.ThrowIfNull(masker);
		ArgumentNullException.ThrowIfNull(scrubber);

		string Clean(string text) => scrubber.Scrub(masker.Mask(text));
		string? CleanOrNull(string? text) => text is null ? null : Clean(text);
		return
		[
			.. results.Select(result => result with
			{
				Command = Clean(result.Command),
				Output = Clean(result.Output),
				Prompt = CleanOrNull(result.Prompt),
				FailureMatch = CleanOrNull(result.FailureMatch),
				Parsed = result.Parsed?.Select(record => new RecordedRecord(
					record.Values.ToDictionary(static pair => pair.Key, pair => Clean(pair.Value), StringComparer.Ordinal),
					record.Lists.ToDictionary(static pair => pair.Key, pair => (IReadOnlyList<string>)[.. pair.Value.Select(Clean)], StringComparer.Ordinal))).ToArray(),
				ParseError = CleanOrNull(result.ParseError),
			}),
		];
	}

	/// <summary>Writes the results as lines of JSON: one line for each command, the keys of a record in ordinal order, so equal results give equal text.</summary>
	/// <param name="results">The results.</param>
	/// <returns>The lines, without line ends.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="results"/> is <see langword="null"/>.</exception>
	public static string[] ToLines(IReadOnlyList<RecordedResult> results)
	{
		ArgumentNullException.ThrowIfNull(results);

		return [.. results.Select(static result => ToNode(result).ToJsonString())];
	}

	/// <summary>Reads results from lines that <see cref="ToLines"/> wrote.</summary>
	/// <param name="lines">The lines.</param>
	/// <returns>The results.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="lines"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">A line is not a result.</exception>
	public static IReadOnlyList<RecordedResult> FromLines(IEnumerable<string> lines)
	{
		ArgumentNullException.ThrowIfNull(lines);

		List<RecordedResult> results = [];
		foreach (string line in lines)
		{
			using JsonDocument document = JsonDocument.Parse(line);
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				throw new InvalidDataException("A line of the results is not a JSON object.");
			}

			IReadOnlyList<RecordedRecord>? parsed = null;
			if (root.GetProperty("parsed") is { ValueKind: JsonValueKind.Array } records)
			{
				parsed = [.. records.EnumerateArray().Select(ToRecord)];
			}

			results.Add(new RecordedResult(
				root.GetProperty("command").GetString()!,
				root.GetProperty("output").GetString()!,
				OptionalText(root, "prompt"),
				root.GetProperty("failed").GetBoolean(),
				OptionalText(root, "failureMatch"),
				parsed,
				OptionalText(root, "parseError")));
		}

		return results;
	}

	/// <summary>Lists every text that the results hold: the commands, the outputs, the prompts, the failure texts, and the keys and values of the parsed records.</summary>
	/// <param name="results">The results.</param>
	/// <returns>The texts.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="results"/> is <see langword="null"/>.</exception>
	public static IEnumerable<string> Texts(IReadOnlyList<RecordedResult> results)
	{
		ArgumentNullException.ThrowIfNull(results);

		return EnumerateTexts(results);
	}

	private static IEnumerable<string> EnumerateTexts(IReadOnlyList<RecordedResult> results)
	{
		foreach (RecordedResult result in results)
		{
			string?[] texts = [result.Command, result.Output, result.Prompt, result.FailureMatch, result.ParseError];
			foreach (string? text in texts)
			{
				if (text is not null)
				{
					yield return text;
				}
			}

			foreach (RecordedRecord record in result.Parsed ?? [])
			{
				foreach (KeyValuePair<string, string> pair in record.Values)
				{
					yield return pair.Key;
					yield return pair.Value;
				}

				foreach (KeyValuePair<string, IReadOnlyList<string>> pair in record.Lists)
				{
					yield return pair.Key;
					foreach (string item in pair.Value)
					{
						yield return item;
					}
				}
			}
		}
	}

	private static string? OptionalText(JsonElement root, string name) => root.GetProperty(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

	private static RecordedRecord ToRecord(JsonElement record) => new(
		record.GetProperty("values").EnumerateObject().ToDictionary(static property => property.Name, static property => property.Value.GetString()!, StringComparer.Ordinal),
		record.GetProperty("lists").EnumerateObject().ToDictionary(static property => property.Name, static property => (IReadOnlyList<string>)[.. property.Value.EnumerateArray().Select(static item => item.GetString()!)], StringComparer.Ordinal));

	private static JsonObject ToNode(RecordedResult result)
	{
		JsonArray? parsed = null;
		if (result.Parsed is not null)
		{
			parsed = new JsonArray();
			foreach (RecordedRecord record in result.Parsed)
			{
				JsonObject values = new();
				foreach (KeyValuePair<string, string> pair in record.Values.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
				{
					values[pair.Key] = pair.Value;
				}

				JsonObject lists = new();
				foreach (KeyValuePair<string, IReadOnlyList<string>> pair in record.Lists.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
				{
					JsonArray items = new();
					foreach (string item in pair.Value)
					{
						items.Add(item);
					}

					lists[pair.Key] = items;
				}

				parsed.Add(new JsonObject { ["values"] = values, ["lists"] = lists });
			}
		}

		return new JsonObject
		{
			["command"] = result.Command,
			["output"] = result.Output,
			["prompt"] = result.Prompt,
			["failed"] = result.Failed,
			["failureMatch"] = result.FailureMatch,
			["parsed"] = parsed,
			["parseError"] = result.ParseError,
		};
	}
}
