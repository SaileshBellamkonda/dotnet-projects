// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for SMS notification delivery and status tracking in the OpsRotaPlus domain.
/// </summary>
/// <remarks>
/// <para>
/// Provides auditable and secure abstraction for SMS operations with pluggable provider support (Twilio, Nexmo, custom gateways).
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Asynchronous methods with cancellation support</item>
///   <item>Provider-agnostic design for SMS delivery and status tracking</item>
///   <item>Comprehensive error handling and audit logging</item>
/// </list>
/// </para>
/// </remarks>
public interface IOpsRotaPlusSmsNotificationService
{
	/// <summary>
	/// Sends an SMS message asynchronously to the specified phone number.
	/// </summary>
	/// <param name="phoneNumber">The recipient's phone number in E.164 format (e.g., <c>+1234567890</c>).</param>
	/// <param name="message">The SMS message content as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the SMS message ID for status tracking.</returns>
	/// <remarks>
	/// The returned message ID can be used to check SMS delivery status using <see cref="GetSmsStatusAsync"/>.
	/// Implementations must ensure the message is delivered securely, reliably, and in compliance with telephony regulations.
	/// A cancelled token ends the wait with an <see cref="OperationCanceledException"/>. A provider whose client cannot abort a request
	/// may still send the message.
	/// </remarks>
	/// <example>
	/// <code>
	/// var smsId = await service.SendSmsAsync(&quot;+1234567890&quot;, &quot;Hello!&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetSmsStatusAsync"/>
	Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves the current status of a previously sent SMS message by its message ID.
	/// </summary>
	/// <param name="smsId">The SMS message ID as a string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="SmsStatus"/> of the message.</returns>
	/// <exception cref="NotSupportedException">Thrown by a provider that has no endpoint to query the status of a message.</exception>
	/// <remarks>
	/// This method allows consumers to track the lifecycle and outcome of SMS messages sent via <see cref="SendSmsAsync"/>.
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
