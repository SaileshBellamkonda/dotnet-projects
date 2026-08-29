// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines the possible statuses for an SMS message throughout its lifecycle in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// This enumeration tracks the state of SMS text messages sent through telephony service providers for notifications and escalation workflows. Status values map to provider-specific codes (e.g., Twilio, Nexmo, Vonage) to ensure interoperability and consistent tracking across different messaging platforms.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Tracking SMS notification delivery status in escalation workflows</item>
/// <item>Monitoring message lifecycle events for operational reporting and analytics</item>
/// <item>Integrating with SMS providers for status synchronization and webhook processing</item>
/// <item>Auditing notification delivery for compliance and service level tracking</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used with <see cref="NotificationType.Sms"/> notifications and SMS service implementations. Status updates are typically received via webhook callbacks from the messaging provider.
/// </para>
/// </remarks>
/// <seealso cref="NotificationType"/>
/// <seealso href="https://www.twilio.com/docs/sms/api/message-resource#message-status-values">Twilio Message Status Values</seealso>
public enum SmsStatus
{
	/// <summary>
	/// Message has been sent but delivery is not yet confirmed.
	/// </summary>
	/// <remarks>
	/// The message was successfully submitted to the provider's network but has not yet reached the recipient's device. This is an intermediate state.
	/// </remarks>
	Sent,

	/// <summary>
	/// Message was successfully delivered to the recipient's device.
	/// </summary>
	/// <remarks>
	/// The message reached the recipient's device and was accepted by the mobile carrier. This is a terminal state indicating successful delivery.
	/// </remarks>
	Delivered,

	/// <summary>
	/// Message failed to send due to an error.
	/// </summary>
	/// <remarks>
	/// The message could not be sent due to technical issues, invalid number, or provider errors. This is a terminal state requiring investigation.
	/// </remarks>
	Failed,

	/// <summary>
	/// Message could not be delivered to the recipient.
	/// </summary>
	/// <remarks>
	/// The message was sent but could not be delivered, possibly due to an inactive number, network issues, or carrier rejection. This is a terminal state.
	/// </remarks>
	Undelivered,

	/// <summary>
	/// Only part of the message content was delivered successfully.
	/// </summary>
	/// <remarks>
	/// For long messages split into multiple segments, some segments were delivered while others failed. This is a terminal state requiring investigation.
	/// </remarks>
	PartiallyDelivered,

	/// <summary>
	/// Message is queued and waiting to be sent.
	/// </summary>
	/// <remarks>
	/// Initial state when a message request has been submitted but not yet processed by the provider. The message is awaiting transmission.
	/// </remarks>
	Queued,

	/// <summary>
	/// Message is currently being transmitted.
	/// </summary>
	/// <remarks>
	/// The message is actively being sent through the provider's network. This is an intermediate state between queued and sent.
	/// </remarks>
	Sending,

	/// <summary>
	/// Message was cancelled before being sent or delivered.
	/// </summary>
	/// <remarks>
	/// The message was manually cancelled by the system or user before it could complete. This is a terminal state.
	/// </remarks>
	Cancelled,

	/// <summary>
	/// Message status is unknown or could not be determined.
	/// </summary>
	/// <remarks>
	/// The message status could not be determined, typically due to synchronization issues, provider errors, or missing status updates. Requires manual investigation.
	/// </remarks>
	Unknown
}
