// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>What deliveries that are not verified yet may cost. Tests register smaller limits than <see cref="Default"/>.</summary>
/// <param name="MaxUnverifiedBytes">The body bytes that all such deliveries may hold at once.</param>
/// <param name="Timeout">How long the body of one of them may take to arrive.</param>
internal sealed record WebhookReadLimits(long MaxUnverifiedBytes, TimeSpan Timeout)
{
	/// <summary>Gets the limits of a host: 64 MiB, and 30 seconds, more than the usual senders wait for an answer.</summary>
	public static WebhookReadLimits Default { get; } = new(64L * 1024 * 1024, TimeSpan.FromSeconds(30));
}
