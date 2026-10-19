// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Proves an already-serialized payload is stored verbatim rather than encoded a second time.
/// </summary>
/// <remarks>
/// <strong>This lives against the real serializer on purpose.</strong> The callers that need it — the REST API's
/// start and raise-event handlers — are covered against a fake client that never serializes anything, so the
/// double-encoding path is invisible from there. A corruption check confirmed exactly that: removing the
/// passthrough broke nothing in the API suite.
/// </remarks>
public sealed class PreSerializedPayloadTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	[Theory]
	[InlineData("""{"n":1}""")]
	[InlineData("""{"big":123456789012345678901234567890}""")]
	[InlineData("""{"emoji":"🚀","escaped":"a\nb"}""")]
	[InlineData("[1,2,3]")]
	[InlineData("null")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_PreSerializedPayload_StoresTheTextVerbatim(string text)
	{
		// Without the passthrough this returns a JSON string LITERAL -- {"n":1} becoming "{\"n\":1}" -- and the
		// workflow receives quoted, escaped text where it expected an object. Nothing throws; the payload even
		// round-trips consistently. It only fails when the workflow tries to read the shape it was promised.
		Assert.Equal(text, _serializer.Serialize(new PreSerializedPayload(text)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_PreSerializedPayload_IgnoresFormatting()
	{
		// Reformatting is re-encoding. A caller asking for indentation cannot be given it without rewriting bytes
		// it explicitly asked to be preserved.
		const string TEXT = """{"a":1,"b":[2,3]}""";

		Assert.Equal(TEXT, _serializer.Serialize(new PreSerializedPayload(TEXT), formatted: true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_BareString_IsStillEncoded_SoTheWrapperIsWhatDecides()
	{
		// The guard against the passthrough being a no-op: an ordinary string must still be encoded, or the
		// wrapper would be decorative and every string payload would silently change meaning.
		Assert.Equal("\"plain\"", _serializer.Serialize("plain"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_PreSerializedPayloadWithNoText_IsNull()
		=> Assert.Null(_serializer.Serialize(new PreSerializedPayload(null)));
}
