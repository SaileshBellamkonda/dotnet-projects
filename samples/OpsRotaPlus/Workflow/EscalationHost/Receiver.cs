// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Http.Json;

namespace GoldBull.OpsRotaPlus.Workflow.EscalationHost;

/// <summary>A message that reached the receiver.</summary>
/// <param name="Channel"><c>sms</c> or <c>chat</c>.</param>
/// <param name="To">The phone number or the chat channel.</param>
/// <param name="Text">The text.</param>
internal sealed record ReceivedMessage(string Channel, string To, string Text);

/// <summary>What the receiver got, oldest first.</summary>
internal sealed class Inbox
{
	private readonly ConcurrentQueue<ReceivedMessage> _messages = new();

	/// <summary>Gets a copy of the messages.</summary>
	public IReadOnlyList<ReceivedMessage> Messages => [.. _messages];

	/// <summary>Keeps a message.</summary>
	/// <param name="message">The message.</param>
	public void Add(ReceivedMessage message) => _messages.Enqueue(message);
}

/// <summary>What a channel posts to the receiver.</summary>
/// <param name="To">The phone number or the chat channel.</param>
/// <param name="Text">The text.</param>
internal sealed record WebhookPost(string To, string Text);

/// <summary>
/// Stands in for the SMS provider and the chat system: both post to the receiver over HTTP, where a vendor adapter would
/// call the vendor.
/// </summary>
/// <param name="clients">Makes the client of the receiver.</param>
internal sealed class ReceiverChannels(IHttpClientFactory clients) : IOpsRotaPlusSmsNotificationService, IOpsRotaPlusSlackNotificationService
{
	/// <summary>The name of the client, whose address is the receiver.</summary>
	public const string CLIENT = "Receiver";

	/// <inheritdoc/>
	public async Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		await PostAsync("sms", phoneNumber, message, cancellationToken).ConfigureAwait(false);
		return Guid.NewGuid().ToString("N");
	}

	/// <inheritdoc/>
	public async Task<bool> SendSlackMessageAsync(string channelId, string message, CancellationToken cancellationToken = default)
	{
		await PostAsync("chat", channelId, message, cancellationToken).ConfigureAwait(false);
		return true;
	}

	private async Task PostAsync(string channel, string to, string text, CancellationToken cancellationToken)
	{
		using HttpClient client = clients.CreateClient(CLIENT);
		using HttpResponseMessage response = await client.PostAsJsonAsync(
			new Uri($"receiver/{channel}", UriKind.Relative), new WebhookPost(to, text), cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
	}
}
