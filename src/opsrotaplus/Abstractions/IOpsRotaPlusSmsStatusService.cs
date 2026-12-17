// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for looking up the delivery status of an SMS message that a provider sent.
/// </summary>
/// <remarks>
/// <para>
/// Only a provider that has an endpoint to query the status of a message implements this interface. A provider that
/// reports delivery only through a webhook, such as Vonage, implements <see cref="IOpsRotaPlusSmsNotificationService"/>
/// and registers no <see cref="IOpsRotaPlusSmsStatusService"/>, so a caller never gets a status member that cannot work.
/// </para>
/// <para>
/// The adapters that implement it register it with the same lifetime and the same service key as
/// <see cref="IOpsRotaPlusSmsNotificationService"/>.
/// </para>
/// </remarks>
/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
public interface IOpsRotaPlusSmsStatusService
{
	/// <summary>
	/// Retrieves the current status of a previously sent SMS message by its message ID.
	/// </summary>
	/// <param name="smsId">The SMS message ID as returned by <see cref="IOpsRotaPlusSmsNotificationService.SendSmsAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="SmsStatus"/> of the message.</returns>
	/// <remarks>
	/// This method allows consumers to track the lifecycle and outcome of SMS messages sent via
	/// <see cref="IOpsRotaPlusSmsNotificationService.SendSmsAsync"/>.
	/// Status values are defined by <see cref="SmsStatus"/> and correspond to telephony industry standards.
	/// A cancelled token ends the wait with an <see cref="OperationCanceledException"/>; a provider whose client cannot abort a request
	/// leaves it running.
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetSmsStatusAsync(smsId);
	/// </code>
	/// </example>
	/// <seealso cref="SmsStatus"/>
	Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default);
}
