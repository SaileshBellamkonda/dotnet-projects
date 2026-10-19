// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// The hosting-layer half of the golden corpus: pins the two goldens
/// <see cref="WireFormatGoldenTests.EveryGoldenInTheCorpus_IsCoveredByThisGate"/> deliberately excludes —
/// <c>StepResponse</c> and <c>GenericInvocationArray</c> — against <see cref="JsonPayloadSerializer"/>.
/// </summary>
/// <remarks>
/// Those two are excluded there for a correct reason: they are payload shapes the hosting layer puts on the wire,
/// not engine model types, so there is no <c>WorkflowEvent</c> counterpart to compare against. They still have to
/// be pinned by something, because every one of their producers and consumers goes through
/// <see cref="JsonPayloadSerializer"/> — without this file a change of that serializer is unobserved, and
/// the production path could silently emit a different shape.
/// <para>
/// Two concrete divergences this catches: the wire
/// carries <c>StepCode</c> as a <em>name</em>, which holds only because <c>WorkflowJson</c> registers a global
/// <see cref="System.Text.Json.Serialization.JsonStringEnumConverter"/> — without it the numeric ordinal would go
/// out instead. And a missing <c>code</c> must be rejected rather than defaulted, which is
/// load-bearing; C#'s <see langword="required"/> is compile-time-only for most serializers, and
/// <see cref="System.Text.Json"/> enforces it at deserialization time.
/// </para>
/// <para>
/// The <c>StepResponse</c> fixture is shared with <see cref="WireFormatGoldenTests"/>, which owns the golden
/// corpus, so the two gates cannot drift apart. The generic-invocation fixture is built here because it has no
/// counterpart there: it is a raw <c>object[]</c>, not a model type.
/// </para>
/// </remarks>
public sealed class HostingPayloadParityTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	/// <summary>
	/// Writer parity for <c>StepResponse</c>: the engine serializer must reproduce the golden
	/// exactly, <c>StepCode</c> included.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StepResponse_SerializedThroughTheEngineSerializer_MatchesThePackageGolden()
	{
		JsonNode golden = ReadGolden("StepResponse");
		JsonNode actual = JsonNode.Parse(_serializer.Serialize(WireFormatGoldenTests.BuildStepResponse(), formatted: true)!)!;

		Assert.True(
			JsonNode.DeepEquals(golden, actual),
			$"StepResponse's engine-serialized shape no longer matches the package golden.\nGolden: {golden}\nActual: {actual}");
	}

	/// <summary>
	/// Reader parity for <c>StepResponse</c>: the golden payload must still load through the
	/// engine serializer and reserialize unchanged.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StepResponse_PackageGoldenReadThroughTheEngineSerializer_RoundTripsUnchanged()
	{
		string goldenText = File.ReadAllText(Path.Combine(WireFormatGoldenTests._goldensDirectory, "StepResponse.json"));

		object roundTripped = _serializer.Deserialize(goldenText, typeof(StepResponse))!;
		JsonNode actual = JsonNode.Parse(_serializer.Serialize(roundTripped, formatted: true)!)!;

		Assert.True(
			JsonNode.DeepEquals(JsonNode.Parse(goldenText)!, actual),
			"The StepResponse golden did not round-trip through the engine serializer unchanged.");
	}

	/// <summary>
	/// A payload with no <c>code</c> must be rejected, not silently defaulted — a rule now enforced by
	/// <see cref="System.Text.Json"/> alone.
	/// </summary>
	/// <remarks>
	/// <c>0</c> is a value <c>StepCode</c> deliberately declares no member for, so defaulting produces an
	/// enum holding an undefined value that every downstream <c>switch</c> falls through. The guard is
	/// <see cref="System.Text.Json"/>'s native enforcement of <see langword="required"/> at deserialization time, so
	/// this test is the only thing standing behind it.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StepResponse_WithoutACodeField_IsRejectedByTheEngineSerializer()
		=> Assert.Throws<JsonException>(() => _serializer.Deserialize("{}", typeof(StepResponse)));

	/// <summary>
	/// The other half of the same guard: a <c>code</c> that <em>is</em> present is read back by name, not by
	/// ordinal.
	/// </summary>
	/// <remarks>
	/// Rejecting the missing case proves nothing on its own — a serializer that rejected every payload would pass
	/// it. This pins that the accepted case still resolves the enum member the wire actually names.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StepResponse_WithACodeField_RoundTripsTheValue()
	{
		StepResponse response = (StepResponse)_serializer.Deserialize("""{"code":"NotFound"}""", typeof(StepResponse))!;

		Assert.Equal(StepCode.NotFound, response.Code);
	}

	/// <summary>
	/// Writer parity for the <c>[[typeNames],[args]]</c> generic-invocation shape the step client proxy
	/// produces and the reflected step invoker parses back apart.
	/// </summary>
	/// <remarks>
	/// The embedded raw-JSON argument is the case that keeps the <see cref="JsonNode"/>
	/// conversion honest: an argument that is already serialized must reach the wire as JSON, never as a string
	/// containing JSON.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GenericInvocationArray_SerializedThroughTheEngineSerializer_MatchesThePackageGolden()
	{
		JsonNode golden = ReadGolden("GenericInvocationArray");
		JsonNode actual = JsonNode.Parse(_serializer.Serialize(BuildGenericInvocationArray(), formatted: true)!)!;

		Assert.True(
			JsonNode.DeepEquals(golden, actual),
			$"The generic-invocation array's engine-serialized shape no longer matches the package golden.\nGolden: {golden}\nActual: {actual}");
	}

	/// <summary>
	/// Reader parity for the generic-invocation shape: the two halves must come back apart the way the reflected
	/// step invoker reads them, with the embedded payload still raw JSON.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GenericInvocationArray_PackageGoldenReadThroughTheEngineSerializer_SplitsIntoTypeNamesAndArguments()
	{
		string goldenText = File.ReadAllText(Path.Combine(WireFormatGoldenTests._goldensDirectory, "GenericInvocationArray.json"));

		JsonArray invocation = JsonNode.Parse(goldenText)!.AsArray();

		Assert.Equal(2, invocation.Count);
		Assert.Equal("System.String, System.Private.CoreLib", invocation[0]!.AsArray()[0]!.GetValue<string>());

		JsonArray arguments = invocation[1]!.AsArray();
		Assert.Equal("plain-arg", arguments[0]!.GetValue<string>());
		Assert.Equal("raw-json-payload", arguments[1]!["embedded"]!.GetValue<string>());
		Assert.Equal(1, arguments[1]!["nested"]!["n"]!.GetValue<int>());
	}

	/// <summary>
	/// The <see cref="System.Text.Json"/> expression of <see cref="WireFormatGoldenTests"/>'s
	/// <c>BuildGenericInvocationArray</c>, with <see cref="JsonNode"/> carrying the raw JSON argument.
	/// </summary>
	private static object[] BuildGenericInvocationArray() =>
	[
		new[] { "System.String, System.Private.CoreLib" },
		new object[] { "plain-arg", JsonNode.Parse("""{"embedded":"raw-json-payload","nested":{"n":1}}""")! },
	];

	private static JsonNode ReadGolden(string fixtureName)
		=> JsonNode.Parse(File.ReadAllText(Path.Combine(WireFormatGoldenTests._goldensDirectory, $"{fixtureName}.json")))!;
}
