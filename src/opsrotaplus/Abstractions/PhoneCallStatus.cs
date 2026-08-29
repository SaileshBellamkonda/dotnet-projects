// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines the possible statuses for a phone call throughout its lifecycle in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// This enumeration tracks the state of voice calls initiated through telephony service providers for notifications and escalation workflows. Status values map to provider-specific codes (e.g., Twilio, Plivo) to ensure interoperability and consistent tracking.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Tracking phone call notification delivery status in escalation workflows</item>
/// <item>Monitoring voice call lifecycle events for operational reporting</item>
/// <item>Integrating with telephony providers for status synchronization</item>
/// <item>Auditing notification delivery and compliance tracking</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used with <see cref="NotificationType.PhoneCall"/> notifications and telephony service implementations. Status updates are typically received via webhook callbacks from the telephony provider.
/// </para>
/// </remarks>
/// <seealso cref="NotificationType"/>
/// <seealso href="https://www.twilio.com/docs/voice/api/call-resource#call-status-values">Twilio Call Status Values</seealso>
public enum PhoneCallStatus
{
	/// <summary>
	/// Call is queued and waiting to be initiated.
	/// </summary>
	/// <remarks>
	/// Initial state when a call request has been submitted but not yet started. The call is awaiting available resources or scheduled execution.
	/// </remarks>
	Queued,

	/// <summary>
	/// Call is currently ringing at the destination.
	/// </summary>
	/// <remarks>
	/// The call has been placed and is ringing at the recipient's device. Waiting for the recipient to answer or reject.
	/// </remarks>
	Ringing,

	/// <summary>
	/// Call is actively in progress and connected.
	/// </summary>
	/// <remarks>
	/// The call has been answered and is currently active. Audio communication is established between parties.
	/// </remarks>
	InProgress,

	/// <summary>
	/// Call has completed successfully.
	/// </summary>
	/// <remarks>
	/// The call was answered and has ended normally. This is a terminal state indicating successful delivery.
	/// </remarks>
	Completed,

	/// <summary>
	/// Call could not complete because the line was busy.
	/// </summary>
	/// <remarks>
	/// The recipient's line was busy when the call was attempted. This is a terminal state that may trigger retry logic.
	/// </remarks>
	Busy,

	/// <summary>
	/// Call failed due to an error or network issue.
	/// </summary>
	/// <remarks>
	/// The call could not be completed due to technical issues, invalid number, or provider errors. This is a terminal state requiring investigation.
	/// </remarks>
	Failed,

	/// <summary>
	/// Call was not answered by the recipient.
	/// </summary>
	/// <remarks>
	/// The call rang but was not answered within the timeout period. This is a terminal state that may trigger escalation to alternative channels.
	/// </remarks>
	NoAnswer,

	/// <summary>
	/// Call was cancelled before completion.
	/// </summary>
	/// <remarks>
	/// The call was manually cancelled by the system or user before it could complete. This is a terminal state.
	/// </remarks>
	Cancelled,

	/// <summary>
	/// Call status is unknown or indeterminate.
	/// </summary>
	/// <remarks>
	/// The call status could not be determined, typically due to synchronization issues or provider errors. Requires manual investigation.
	/// </remarks>
	Unknown
}
