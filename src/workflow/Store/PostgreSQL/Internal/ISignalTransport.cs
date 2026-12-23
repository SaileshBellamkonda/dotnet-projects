// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Sends a batch of notifications for <see cref="SignalSender"/>: the seam a test replaces so that the combining of
/// signals can be proven without a database.
/// </summary>
internal interface ISignalTransport
{
	/// <summary>Sends the notifications of a batch together, in the order given.</summary>
	/// <param name="signals">The channel and payload of each notification, at least one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes once the notifications are committed.</returns>
	Task SendAsync(IReadOnlyList<(string Channel, string Payload)> signals, CancellationToken cancellationToken = default);
}
