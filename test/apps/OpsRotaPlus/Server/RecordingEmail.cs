// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.OpsRotaPlus.Notifications;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>Stands in for the email adapter: keeps each page that would have been sent.</summary>
internal sealed class RecordingEmail : IOpsRotaPlusEmailNotificationService
{
	public ConcurrentQueue<(string To, string Subject, string Body)> Sent { get; } = new();

	public Task<bool> SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
	{
		Sent.Enqueue((toEmail, subject, body));
		return Task.FromResult(true);
	}
}
