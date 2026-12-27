// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines the workflow step that looks up the status of an SMS message that was sent through
/// <see cref="IOpsRotaPlusSmsNotificationSteps"/>.
/// </summary>
/// <remarks>
/// A step library implements this interface only for a provider that has an endpoint to query the status of a message. A provider that
/// reports delivery only through a webhook has the send steps and no status steps.
/// </remarks>
/// <seealso cref="IOpsRotaPlusSmsNotificationSteps"/>
public interface IOpsRotaPlusSmsStatusSteps
{
	/// <summary>
	/// Gets the status of a previously sent SMS message asynchronously.
	/// </summary>
	/// <param name="smsId">The unique identifier of the SMS message whose status is to be retrieved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="SmsStatus"/> enum value indicating the current status of the SMS message.</returns>
	/// <remarks>
	/// The step looks the message up at the SMS provider by its id. Possible return values include:
	/// <list type="bullet">
	///   <item><see cref="SmsStatus.Sent"/>: The SMS has been successfully sent.</item>
	///   <item><see cref="SmsStatus.Delivered"/>: The SMS has been delivered to the recipient.</item>
	///   <item><see cref="SmsStatus.Failed"/>: The SMS failed to send.</item>
	///   <item><see cref="SmsStatus.Undelivered"/>: The SMS could not be delivered.</item>
	///   <item><see cref="SmsStatus.PartiallyDelivered"/>: The SMS was only partially delivered.</item>
	///   <item><see cref="SmsStatus.Queued"/>: The SMS is queued for sending.</item>
	///   <item><see cref="SmsStatus.Sending"/>: The SMS is currently being sent.</item>
	///   <item><see cref="SmsStatus.Cancelled"/>: The SMS sending was cancelled.</item>
	///   <item><see cref="SmsStatus.Unknown"/>: The status of the SMS is unknown.</item>
	/// </list>
	/// Implementations must handle various states and ensure accurate status reporting.
	/// </remarks>
	/// <seealso cref="SmsStatus"/>
	[Step(Name = "OpsRotaPlus/GetSmsStatus", Version = "V1", Label = "Get the status of an SMS",
		Description = "Asks the SMS provider for the status of a message.", ConnectionsMarked = true)]
	Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default);
}
