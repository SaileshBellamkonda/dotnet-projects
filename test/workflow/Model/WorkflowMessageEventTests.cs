// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow;

/// <summary>Proves <see cref="WorkflowMessageEvent"/> keeps what it is built with.</summary>
public sealed class WorkflowMessageEventTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_EveryValue_IsKept()
	{
		JsonNode body = new JsonObject { ["order"] = 42 };
		Dictionary<string, string> headers = new() { ["tenant"] = "north" };
		DateTimeOffset sentAt = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

		WorkflowMessageEvent message = new("orders", "message-1", "created", "application/json", body, headers, sentAt);

		Assert.Equal("orders", message.Source);
		Assert.Equal("message-1", message.MessageId);
		Assert.Equal("created", message.Subject);
		Assert.Equal("application/json", message.ContentType);
		Assert.Same(body, message.Body);
		Assert.Same(headers, message.Headers);
		Assert.Equal(sentAt, message.SentAt);
	}
}
