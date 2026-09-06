// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Presents an <see cref="ICliOutputParser"/> to the structured chain: the records it returns become a JSON array of objects.
/// </summary>
/// <remarks>
/// <para>
/// This is the continuity path. A host that registered a CLI parser (<see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/>, or <c>UseTextExtractTemplates</c>) gets structured documents without registering
/// anything else, at <see cref="StructuredParserPriorities.CLI_ADAPTER"/>, after the conventional parsers of the chain. Each <see cref="ParsedRecord"/> becomes one object: a scalar column is a string
/// property, a list column is an array of strings (a key present in both maps keeps the list). The platforms are asked
/// the way a session asks them (see <see cref="CliOutputParserInvoker"/>): the platform name first, then the fallbacks
/// of the driver that the name resolves to in the registry as a device type.
/// </para>
/// <para>
/// A scalar column that the record carries a typed value for (<see cref="ParsedRecord.TypedValues"/>) takes the JSON form of its kind: an integer or an unsigned integer is a JSON number with the exact digits, a Boolean is
/// <c>true</c> or <c>false</c>, a canonical text (an address, a hardware address, a duration) is a string, and an absent typed value is no property at all, so the captured text of an empty or an invalid cell never
/// appears in the document. A column therefore never changes its JSON type between rows, but a row can lack the property that another row has. A number above 2^53 is exact in the text of the document and loses
/// precision in a reader that reads JSON numbers as doubles. A record without typed values gives the document of strings and arrays that records have always given.
/// </para>
/// <para>
/// The token of the chain reaches the CLI parser, so the time limit of the chain also stops a parser that observes it.
/// The text of the CLI parser's own <see cref="ParseOutcome.Error"/> is not forwarded: it can quote a line of the
/// output. The chain reports a reason instead. A parsed outcome without records is
/// a failure, as it is for the session. An <see cref="ParseStatus.Empty"/> outcome is a document, the empty array, so the chain asks no further parser.
/// </para>
/// </remarks>
/// <param name="parser">The CLI parser.</param>
/// <param name="registry">The driver registry that names the fallback platforms of a platform. It is required: the adapter has no registry of its own to fall back to, so <see langword="null"/> is refused with a fixed message (<see cref="InvalidOperationException"/>).</param>
internal sealed class CliOutputParserAdapter(ICliOutputParser parser, DeviceDriverRegistry? registry) : IStructuredOutputParser
{
	private const string NO_REGISTRY_MESSAGE = "The output parser adapter names the fallback platforms of a platform from a driver registry, and none was given. Pass the driver registry that the driver configuration of the host builds.";

	private readonly ICliOutputParser _parser = parser ?? throw new ArgumentNullException(nameof(parser));
	private readonly DeviceDriverRegistry _registry = registry ?? throw new InvalidOperationException(NO_REGISTRY_MESSAGE);
	private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _fallbacks = new(StringComparer.OrdinalIgnoreCase);

	/// <inheritdoc/>
	public string Name => "cli-output-parser";

	/// <inheritdoc/>
	public int Priority => StructuredParserPriorities.CLI_ADAPTER;

	/// <inheritdoc/>
	public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(rawOutput);
		cancellationToken.ThrowIfCancellationRequested();

		ParseOutcome outcome = CliOutputParserInvoker.TryParse(_parser, PlatformsOf(platform), command, rawOutput, hostname, templateName, cancellationToken);
		if (CliOutputParserInvoker.IsStructured(outcome))
		{
			return StructuredParseOutcome.Parsed(ToDocument(outcome.Records));
		}

		return outcome.Status switch
		{
			ParseStatus.Empty => StructuredParseOutcome.Parsed(new JsonArray()),
			ParseStatus.TemplateNotFound => StructuredParseOutcome.NotFound(),
			_ => StructuredParseOutcome.Failed(),
		};
	}

	private IReadOnlyList<string> PlatformsOf(string platform)
	{
		IReadOnlyList<string> fallbacks = FallbacksOf(platform);
		return fallbacks.Count == 0 ? [platform] : [platform, .. fallbacks];
	}

	private IReadOnlyList<string> FallbacksOf(string platform)
	{
		if (_fallbacks.TryGetValue(platform, out IReadOnlyList<string>? known))
		{
			return known;
		}

		// A name that is no device type has no fallbacks and is not remembered, so the table is bounded by the registry.
		if (!_registry.IsSupported(platform))
		{
			return [];
		}

		return _fallbacks.GetOrAdd(platform, ResolveFallbacks);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The driver factory of a host and an override of GetTemplatePlatforms are third-party code; a failure there costs the fallbacks of that platform and nothing else.")]
	private IReadOnlyList<string> ResolveFallbacks(string platform)
	{
		try
		{
			// FallbacksOf calls this for a registered platform only. Creating a driver validates its whole description, so the
			// answer is remembered for the platform.
			return [.. _registry.Resolve(platform).GetTemplatePlatforms(platform).Skip(1).Where(fallback => !string.Equals(fallback, platform, StringComparison.OrdinalIgnoreCase))];
		}
		catch (Exception)
		{
			return [];
		}
	}

	private static void AddTyped(JsonObject row, string key, ParsedValue typed)
	{
		// The non-generic overloads: the generic one needs a serializer, which trimming and native AOT cannot provide. An absent value adds nothing.
		if (typed.TryGetInteger(out long integer))
		{
			row[key] = JsonValue.Create(integer);
		}
		else if (typed.TryGetUnsignedInteger(out ulong unsignedInteger))
		{
			row[key] = JsonValue.Create(unsignedInteger);
		}
		else if (typed.TryGetBoolean(out bool flag))
		{
			row[key] = JsonValue.Create(flag);
		}
		else if (typed.TryGetText(out string text))
		{
			row[key] = JsonValue.Create(text);
		}
	}

	private static JsonArray ToDocument(IReadOnlyList<ParsedRecord> records)
	{
		JsonArray rows = [];
		foreach (ParsedRecord record in records)
		{
			JsonObject row = [];
			bool hasTyped = record.TypedValues.Count != 0;
			foreach (KeyValuePair<string, string> value in record.Values)
			{
				if (hasTyped && record.TypedValues.TryGetValue(value.Key, out ParsedValue typed))
				{
					AddTyped(row, value.Key, typed);
					continue;
				}

				row[value.Key] = JsonValue.Create(value.Value);
			}

			foreach (KeyValuePair<string, IReadOnlyList<string>> list in record.ListValues)
			{
				JsonArray items = [];
				foreach (string item in list.Value)
				{
					// The non-generic overload: the generic one needs a serializer, which trimming and native AOT cannot provide.
					JsonNode? element = JsonValue.Create(item);
					items.Add(element);
				}

				row[list.Key] = items;
			}

			JsonNode document = row;
			rows.Add(document);
		}

		return rows;
	}
}
