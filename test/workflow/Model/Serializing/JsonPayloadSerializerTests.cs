// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Proves <see cref="JsonPayloadSerializer"/> — the engine's <see cref="IPayloadSerializer"/> implementation over
/// <see cref="WorkflowJson.Wire"/>.
/// </summary>
public sealed class JsonPayloadSerializerTests
{
	private sealed record Payload(string Name, int Count);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_NullValue_ReturnsNull()
	{
		JsonPayloadSerializer serializer = new();

		Assert.Null(serializer.Serialize(null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_UsesCamelCaseAndOmitsNulls()
	{
		JsonPayloadSerializer serializer = new();

		string json = serializer.Serialize(new Payload("golden", 3))!;

		Assert.Equal("""{"name":"golden","count":3}""", json);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_Formatted_ProducesIndentedOutput()
	{
		JsonPayloadSerializer serializer = new();

		string json = serializer.Serialize(new Payload("golden", 3), formatted: true)!;

		Assert.Contains("\n", json, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_NullOrEmpty_ReturnsNull()
	{
		JsonPayloadSerializer serializer = new();

		Assert.Null(serializer.Deserialize(null, typeof(Payload)));
		Assert.Null(serializer.Deserialize(string.Empty, typeof(Payload)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_RoundTripsWhatSerializeProduced()
	{
		JsonPayloadSerializer serializer = new();
		Payload original = new("golden", 3);

		string json = serializer.Serialize(original)!;
		Payload roundTripped = (Payload)serializer.Deserialize(json, typeof(Payload))!;

		Assert.Equal(original, roundTripped);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_IsCaseInsensitiveOnPropertyNames()
	{
		JsonPayloadSerializer serializer = new();

		Payload result = (Payload)serializer.Deserialize("""{"NAME":"golden","COUNT":3}""", typeof(Payload))!;

		Assert.Equal(new Payload("golden", 3), result);
	}
}
