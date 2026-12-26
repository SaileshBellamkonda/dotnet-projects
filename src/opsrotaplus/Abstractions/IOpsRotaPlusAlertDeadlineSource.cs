// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Tells the deadline of a ticket. A host implements this for its ticket system and registers it.
/// </summary>
/// <remarks>
/// <para>
/// A source answers in one of three ways. It returns an <see cref="AlertTicketDeadline"/> when it found the ticket,
/// <see langword="null"/> when it asked and there is no such ticket, and it throws when it cannot tell.
/// </para>
/// <para>
/// An exception or a timeout means unavailable and never means that there is no deadline: the last known deadline and
/// hold stay in force. So never answer <see langword="null"/> or an empty answer for a failed call. The exception text
/// is neither logged nor recorded.
/// </para>
/// <para>
/// The source is called again and again and from several processes at once, so it must only read. Honour the
/// cancellation token, which also carries the time limit of the call.
/// </para>
/// </remarks>
public interface IOpsRotaPlusAlertDeadlineSource
{
	/// <summary>
	/// Looks a ticket up.
	/// </summary>
	/// <param name="ticketReference">The reference that was linked to the alert.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the source knows, or <see langword="null"/> when there is no such ticket.</returns>
	Task<AlertTicketDeadline?> GetAsync(string ticketReference, CancellationToken cancellationToken = default);
}
