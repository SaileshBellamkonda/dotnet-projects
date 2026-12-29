// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves the records that step libraries and the webhook receiver share: they keep their values through the engine's
/// default serializer, and <see cref="FileContentV1"/> holds exactly one of its two values.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SharedRecordTests
{
	/// <summary>Verifies that each form of the content comes back as it was, an empty text included.</summary>
	/// <param name="text">The text.</param>
	/// <param name="localPath">The path.</param>
	/// <param name="json">The expected wire form.</param>
	[Theory]
	[InlineData("a;b", null, """{"text":"a;b"}""")]
	[InlineData("", null, """{"text":""}""")]
	[InlineData(null, "/data/in.csv", """{"localPath":"/data/in.csv"}""")]
	public void FileContent_RoundTrips(string? text, string? localPath, string json)
	{
		FileContentV1 content = new(text, localPath);

		string? serialized = JsonPayloadSerializer.Default.Serialize(content);

		Assert.Equal(json, serialized);
		Assert.Equal(content, JsonPayloadSerializer.Default.Deserialize(serialized, typeof(FileContentV1)));
	}

	/// <summary>Verifies that neither none nor both of the values make a content, and that a path is not blank.</summary>
	/// <param name="text">The text.</param>
	/// <param name="localPath">The path.</param>
	[Theory]
	[InlineData(null, null)]
	[InlineData("text", "/data/in.csv")]
	[InlineData("", "/data/in.csv")]
	[InlineData(null, "")]
	[InlineData(null, " ")]
	public void FileContent_NotExactlyOne_IsRefused(string? text, string? localPath)
	{
		Assert.Throws<ArgumentException>(() => new FileContentV1(text, localPath));
	}

	/// <summary>Verifies that reading stored JSON applies the same rule.</summary>
	/// <param name="json">The stored JSON.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("""{"text":"a","localPath":"/b"}""")]
	public void FileContent_ReadFromJsonThatBreaksTheRule_IsRefused(string json)
	{
		Assert.Throws<ArgumentException>(() => JsonPayloadSerializer.Default.Deserialize(json, typeof(FileContentV1)));
	}

	/// <summary>Verifies that a webhook event keeps every member, the header names as sent.</summary>
	[Fact]
	public void WebhookEvent_RoundTrips()
	{
		WorkflowWebhookEvent sent = new(
			"orders",
			"0f3a",
			"order.created",
			new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2)),
			JsonNode.Parse("""{"id":123456789012345678,"Tags":["a",null]}"""),
			new Dictionary<string, string> { ["X-GitHub-Event"] = "push" });

		WorkflowWebhookEvent received = Assert.IsType<WorkflowWebhookEvent>(
			JsonPayloadSerializer.Default.Deserialize(JsonPayloadSerializer.Default.Serialize(sent), typeof(WorkflowWebhookEvent)));

		Assert.Equal(sent.Hook, received.Hook);
		Assert.Equal(sent.DeliveryId, received.DeliveryId);
		Assert.Equal(sent.EventType, received.EventType);
		Assert.Equal(sent.ReceivedAt, received.ReceivedAt);
		Assert.Equal(sent.ReceivedAt.Offset, received.ReceivedAt.Offset);
		Assert.True(JsonNode.DeepEquals(sent.Body, received.Body));
		Assert.Equal(sent.Headers, received.Headers);
	}

	/// <summary>Verifies that the optional members of an event may be absent.</summary>
	[Fact]
	public void WebhookEvent_WithoutTypeAndBody_RoundTrips()
	{
		WorkflowWebhookEvent sent = new("orders", "0f3a", EventType: null, DateTimeOffset.UnixEpoch, Body: null, new Dictionary<string, string>());

		WorkflowWebhookEvent received = Assert.IsType<WorkflowWebhookEvent>(
			JsonPayloadSerializer.Default.Deserialize(JsonPayloadSerializer.Default.Serialize(sent), typeof(WorkflowWebhookEvent)));

		Assert.Null(received.EventType);
		Assert.Null(received.Body);
		Assert.Empty(received.Headers);
	}
}
