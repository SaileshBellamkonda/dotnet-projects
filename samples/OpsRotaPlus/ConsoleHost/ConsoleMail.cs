// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.OpsRotaPlus.ConsoleHost;

/// <summary>An e-mail the sample would have sent.</summary>
/// <param name="To">The address.</param>
/// <param name="Subject">The subject.</param>
/// <param name="Body">The body.</param>
internal sealed record SampleMail(string To, string Subject, string Body);

/// <summary>A stand-in for a mail adapter: it writes the message to the log and sends nothing.</summary>
/// <param name="logger">The log.</param>
internal sealed partial class ConsoleMail(ILogger<ConsoleMail> logger) : IOpsRotaPlusEmailNotificationService
{
	private readonly ConcurrentQueue<SampleMail> _sent = new();

	/// <summary>Gets the messages so far, oldest first.</summary>
	/// <value>A copy of the list.</value>
	public IReadOnlyList<SampleMail> Sent => [.. _sent];

	/// <inheritdoc/>
	public Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
	{
		_sent.Enqueue(new SampleMail(toEmail, subject, body));
		LogMail(toEmail, subject, body);
		return Task.FromResult(true);
	}

	[LoggerMessage(Level = LogLevel.Information, Message = "E-mail that would go to {To}. Subject: {Subject}\n{Body}")]
	private partial void LogMail(string to, string subject, string body);
}
