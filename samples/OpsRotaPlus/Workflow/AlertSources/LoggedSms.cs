// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.OpsRotaPlus.Workflow.AlertSources;

/// <summary>A text the sample would have sent.</summary>
/// <param name="To">The phone number.</param>
/// <param name="Text">The text.</param>
internal sealed record SentSms(string To, string Text);

/// <summary>A stand-in for an SMS adapter: it writes the message to the log and sends nothing.</summary>
/// <param name="logger">The log.</param>
internal sealed partial class LoggedSms(ILogger<LoggedSms> logger) : IOpsRotaPlusSmsNotificationService
{
	private readonly ConcurrentQueue<SentSms> _sent = new();

	/// <summary>Gets the messages so far, oldest first.</summary>
	public IReadOnlyList<SentSms> Sent => [.. _sent];

	/// <inheritdoc/>
	public Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		_sent.Enqueue(new SentSms(phoneNumber, message));
		LogSms(phoneNumber, message);
		return Task.FromResult<string?>(Guid.NewGuid().ToString("N"));
	}

	[LoggerMessage(Level = LogLevel.Information, Message = "SMS that would go to {To}:\n{Text}")]
	private partial void LogSms(string to, string text);
}
