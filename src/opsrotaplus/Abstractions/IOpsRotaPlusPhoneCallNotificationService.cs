// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for initiating and tracking phone call notifications within the OpsRotaPlus domain.
/// </summary>
/// <remarks>
/// <para>
/// Abstracts outbound phone call orchestration with support for multiple telephony providers (SIP, VoIP, PSTN, cloud APIs).
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Asynchronous operations for call initiation and status retrieval</item>
///   <item>Pluggable infrastructure for various telephony providers</item>
///   <item>Full lifecycle tracking with unique call identifiers</item>
/// </list>
/// </para>
/// <para>
/// <b>See also:</b>
/// <list type="bullet">
///   <item><see cref="PhoneCallStatus"/></item>
///   <item><see href="https://www.twilio.com/docs/voice/api"/></item>
///   <item><see href="https://learn.microsoft.com/en-us/azure/communication-services/quickstarts/voice-calling"/></item>
/// </list>
/// </para>
/// </remarks>
public interface IOpsRotaPlusPhoneCallNotificationService
{
	/// <summary>
	/// Initiates a phone call asynchronously to the specified phone number with a message, returning a unique call ID for tracking.
	/// </summary>
	/// <param name="phoneNumber">The recipient's phone number in E.164 format (e.g., <c>+1234567890</c>); must be valid and non-empty.</param>
	/// <param name="message">The message to be delivered during the call; must be non-empty and within provider length limits.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a string representing the unique call ID for status tracking and auditing.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="phoneNumber"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown if <paramref name="phoneNumber"/> is not in E.164 format, is blacklisted, or <paramref name="message"/> is empty or exceeds allowed length.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the telephony provider is unavailable or the operation cannot be completed.</exception>
	/// <remarks>
	/// <para>
	/// This method initiates an outbound phone call using the configured telephony provider. The returned call ID is opaque and implementation-defined, and can be used to query the call status via <see cref="GetPhoneCallStatusAsync"/>.
	/// </para>
	/// <para>
	/// <b>Operational notes:</b>
	/// <list type="bullet">
	///   <item>All operations are asynchronous. A cancelled token ends the wait with an <see cref="OperationCanceledException"/>; a provider whose client cannot abort a request may still place the call.</item>
	///   <item>Implementations must validate input, enforce message length/content rules, and handle provider-specific errors.</item>
	///   <item>Call attempts, outcomes, and errors should be logged for compliance and diagnostics.</item>
	///   <item>Idempotency is recommended to prevent duplicate notifications in retry scenarios.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var callId = await service.MakePhoneCallAsync(&quot;+1234567890&quot;, &quot;Your appointment is scheduled.&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="GetPhoneCallStatusAsync"/>
	Task<string?> MakePhoneCallAsync(string phoneNumber, string message, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves the current status of a previously initiated phone call by its call ID, enabling full lifecycle tracking and troubleshooting.
	/// </summary>
	/// <param name="callId">The unique identifier of the phone call to query; must be a valid call ID returned by <see cref="MakePhoneCallAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="PhoneCallStatus"/> of the call, reflecting its current state.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="callId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown if <paramref name="callId"/> is invalid or not recognized by the provider.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the provider is unavailable or the status cannot be retrieved.</exception>
	/// <remarks>
	/// <para>
	/// This method allows consumers to track the lifecycle and outcome of phone calls initiated via <see cref="MakePhoneCallAsync"/>. Status values are defined by <see cref="PhoneCallStatus"/> and correspond to telephony industry standards. A cancelled token ends the wait with an <see cref="OperationCanceledException"/>; a provider whose client cannot abort a request leaves it running.
	/// </para>
	/// <para>
	/// <b>Status values:</b>
	/// <list type="bullet">
	///   <item><see cref="PhoneCallStatus.Queued"/>: The call is queued and waiting to be initiated.</item>
	///   <item><see cref="PhoneCallStatus.Ringing"/>: The call is ringing the recipient's phone.</item>
	///   <item><see cref="PhoneCallStatus.InProgress"/>: The call is currently connected and in progress.</item>
	///   <item><see cref="PhoneCallStatus.Completed"/>: The call was completed successfully and the message was delivered.</item>
	///   <item><see cref="PhoneCallStatus.Busy"/>: The recipient's line is busy and the call could not be completed.</item>
	///   <item><see cref="PhoneCallStatus.Failed"/>: The call failed to connect due to a technical or provider error.</item>
	///   <item><see cref="PhoneCallStatus.NoAnswer"/>: The call was not answered by the recipient within the allowed time.</item>
	///   <item><see cref="PhoneCallStatus.Cancelled"/>: The call was cancelled before being answered or completed.</item>
	///   <item><see cref="PhoneCallStatus.Unknown"/>: The status of the call could not be determined.</item>
	/// </list>
	/// </para>
	/// <para>
	/// <b>Operational notes:</b>
	/// <list type="bullet">
	///   <item>Consumers should poll or subscribe for status changes to implement escalation, retries, or analytics.</item>
	///   <item>Implementations should map provider-specific codes to <see cref="PhoneCallStatus"/> values for consistency.</item>
	///   <item>Unknown or new status values should be handled gracefully by consumers.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var status = await service.GetPhoneCallStatusAsync(callId);
	/// if (status == PhoneCallStatus.Completed) { /* proceed */ }
	/// </code>
	/// </example>
	/// <seealso cref="PhoneCallStatus"/>
	Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default);
}
