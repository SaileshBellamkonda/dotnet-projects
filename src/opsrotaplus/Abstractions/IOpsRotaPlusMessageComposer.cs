// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Writes the message of a notification about an alert.
/// </summary>
/// <remarks>
/// Replace this to word messages differently or to add a link that belongs to the recipient.
/// </remarks>
public interface IOpsRotaPlusMessageComposer
{
	/// <summary>
	/// Writes the subject and body for one recipient.
	/// </summary>
	/// <param name="alert">The alert.</param>
	/// <param name="level">The escalation level, or 0 for a notification that belongs to no level.</param>
	/// <param name="recipientUserId">The <see cref="User.Id"/> of the recipient. It is <see cref="Guid.Empty"/> for a post to the channel of a group.</param>
	/// <param name="channel">The channel the message goes out on.</param>
	/// <param name="purpose">Why the person is notified.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the message, within the length limits of <see cref="AlertMessage"/>.</returns>
	/// <remarks>
	/// The method is asynchronous so that an implementation can create something for the recipient, such as a link.
	/// A retried send composes again. Put no secret in a message and limit how much alert data it quotes.
	/// </remarks>
	Task<AlertMessage> ComposeAsync(Alert alert, int level, Guid recipientUserId, NotificationType channel, AlertNotificationPurpose purpose, CancellationToken cancellationToken = default);
}
