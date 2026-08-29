// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines the notification channels available for message delivery in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// This enumeration specifies the communication channels that can be used to deliver notifications to users, groups, or external systems during escalation workflows, shift assignments, and operational events. Each channel has specific configuration requirements and delivery characteristics.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Configuring escalation matrix notification preferences and delivery channels</item>
/// <item>Selecting notification methods for shift assignments and reminders</item>
/// <item>Integrating with external messaging platforms and services</item>
/// <item>Supporting multi-channel notification strategies for reliability</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used with <see cref="EscalationMatrix"/> and notification service implementations. Each channel may require specific configuration such as SMTP settings, API credentials, or webhook URLs.
/// </para>
/// </remarks>
/// <seealso cref="EscalationMatrix"/>
/// <seealso cref="EscalationAction"/>
public enum NotificationType
{
	/// <summary>
	/// Email notification via SMTP or email service provider.
	/// </summary>
	/// <remarks>
	/// Delivers messages to user email addresses. Requires SMTP configuration or email service integration (e.g., SendGrid, Office 365).
	/// </remarks>
	Email,

	/// <summary>
	/// SMS text message via telephony service provider.
	/// </summary>
	/// <remarks>
	/// Sends text messages to user phone numbers. Requires integration with SMS providers (e.g., Twilio, Nexmo). Tracked via <see cref="OpsRotaPlus.SmsStatus"/>.
	/// </remarks>
	Sms,

	/// <summary>
	/// Voice phone call via telephony service provider.
	/// </summary>
	/// <remarks>
	/// Initiates voice calls to user phone numbers. Requires integration with voice providers (e.g., Twilio Voice). Tracked via <see cref="OpsRotaPlus.PhoneCallStatus"/>.
	/// </remarks>
	PhoneCall,

	/// <summary>
	/// Push notification to mobile or desktop applications.
	/// </summary>
	/// <remarks>
	/// Delivers real-time alerts to registered devices via push notification services (e.g., Firebase Cloud Messaging, Apple Push Notification Service).
	/// </remarks>
	PushNotification,

	/// <summary>
	/// HTTP POST request to external webhook endpoint.
	/// </summary>
	/// <remarks>
	/// Sends notification data to custom webhook URLs for integration with external systems and automation platforms. Supports custom payload formats.
	/// </remarks>
	Webhook,

	/// <summary>
	/// Message to Slack channel or direct message.
	/// </summary>
	/// <remarks>
	/// Posts messages to Slack workspaces via Slack API or webhook integration. Supports rich formatting, mentions, and interactive elements.
	/// </remarks>
	Slack,

	/// <summary>
	/// Message to Microsoft Teams channel or chat.
	/// </summary>
	/// <remarks>
	/// Sends notifications to Microsoft Teams channels or chats via Teams API or webhook connector. Supports adaptive cards and rich formatting.
	/// </remarks>
	MicrosoftTeams
}
