// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves payloads survive this API byte-for-byte.
/// </summary>
/// <remarks>
/// <strong>The API forwards payloads; it does not own them.</strong> A workflow's input, output and history events
/// are whatever the configured serializer wrote, and the store treats them as opaque text. Every corruption
/// available here is silent — a re-serialize normalizes number formats and escapes, a parse-and-reprint drops
/// precision, a string round-trip rewrites unicode — and none of it fails anything. The workflow simply receives
/// something slightly different from what the caller sent.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PayloadFidelityTests
{
	/// <summary>Payloads chosen because each breaks a different naive implementation.</summary>
	public static TheoryData<string> HostilePayloads() =>
	[
		// Precision beyond double, which any parse-to-number-and-reprint silently truncates.
		"""{"big":123456789012345678901234567890,"precise":0.1000000000000000055511151231257827}""",
		// Non-BMP and combining characters, which a re-encode may normalize or re-escape.
		"""{"emoji":"🚀 é́","cjk":"漢字"}""",
		// Nested nulls and empties, which a "clean up the payload" pass loves to drop.
		"""{"a":null,"b":{"c":null,"d":[]},"e":[null,null]}""",
		// Already-escaped sequences that a decode/re-encode cycle would rewrite into literals.
		"""{"escaped":"line\nbreak\ttab A \\" }""",
		// Not an object at all -- the engine never promised the payload is a JSON object.
		"[1,2,3]",
	];

	[Theory]
	[MemberData(nameof(HostilePayloads))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToStoredText_PreservesThePayloadExactly(string payload)
	{
		// GetRawText rather than a re-serialize. Re-serializing normalizes number formats and escape sequences, so
		// a payload that round-tripped through this API would stop being byte-identical to the one sent.
		using JsonDocument document = JsonDocument.Parse(payload);

		string? stored = PayloadPassthrough.ToStoredText(document.RootElement);

		Assert.Equal(payload, stored);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToStoredText_AbsentPayload_IsNullRatherThanEmptyOrTheLiteralNull()
	{
		// Three outcomes that all look alike downstream and mean different things: no input supplied, an input of
		// the JSON null literal, and an empty string. Only the first should become null.
		Assert.Null(PayloadPassthrough.ToStoredText(null));
		Assert.Null(PayloadPassthrough.ToStoredText(default(JsonElement)));

		using JsonDocument nullLiteral = JsonDocument.Parse("null");
		Assert.Equal("null", PayloadPassthrough.ToStoredText(nullLiteral.RootElement));
	}

	[Theory]
	[MemberData(nameof(HostilePayloads))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HistoryRaw_ForwardsAStoredEventUnchanged(string payload)
	{
		// End to end this time: through the store, through the handler's Describe, through response serialization.
		// The typed fields are a convenience laid over the event; Raw is the contract, and it must be lossless.
		FakeWorkflowStore store = new()
		{
			Snapshot = SampleSnapshot(),
			History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = payload }],
		};

		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement[]? events = await client
			.GetFromJsonAsync<JsonElement[]>(new Uri("/v1/api/default/workflows/i/executions/e/history", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		JsonElement raw = Assert.Single(events!).GetProperty("raw");

		// Compared as parsed trees, not as text: the response is re-serialized on the way out, so insignificant
		// whitespace legitimately differs. What must not differ is any value.
		using JsonDocument expected = JsonDocument.Parse(payload);
		Assert.Equal(
			JsonSerializer.Serialize(expected.RootElement),
			JsonSerializer.Serialize(raw));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InstanceInputAndOutput_AreForwardedAsTextAndNeverReparsed()
	{
		// Input and Output are strings on the wire, deliberately: the engine does not guarantee they are JSON, so
		// surfacing them as objects would either corrupt a non-JSON payload or fail on it.
		const string INPUT = """{"n":123456789012345678901234567890}""";
		FakeWorkflowStore store = new()
		{
			Snapshot = SampleSnapshot() with { Input = INPUT, Output = "not json at all" },
		};

		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement body = await client
			.GetFromJsonAsync<JsonElement>(new Uri("/v1/api/default/workflows/i", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(JsonValueKind.String, body.GetProperty("input").ValueKind);
		Assert.Equal(INPUT, body.GetProperty("input").GetString());
		Assert.Equal("not json at all", body.GetProperty("output").GetString());
	}

	private static WorkflowSnapshot SampleSnapshot() => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "i", ExecutionId = "e" },
		Name = "Sample",
		Status = WorkflowStatus.Running,
		CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc),
	};
}
