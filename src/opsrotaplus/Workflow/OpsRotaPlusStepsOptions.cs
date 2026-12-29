// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Settings of the OpsRotaPlus steps, the escalation workflow and the alert service.
/// </summary>
public sealed class OpsRotaPlusStepsOptions
{
	/// <summary>Gets or sets the service key of the e-mail notification service.</summary>
	/// <value>The key, or <see langword="null"/> for the service registered without one.</value>
	public string? EmailServiceKey { get; set; }

	/// <summary>Gets or sets the service key of the SMS notification and status services.</summary>
	/// <value>The key, or <see langword="null"/> for the services registered without one.</value>
	public string? SmsServiceKey { get; set; }

	/// <summary>Gets or sets the service key of the phone call notification service.</summary>
	/// <value>The key, or <see langword="null"/> for the service registered without one.</value>
	public string? PhoneCallServiceKey { get; set; }

	/// <summary>Gets or sets the service key of the push notification service.</summary>
	/// <value>The key, or <see langword="null"/> for the service registered without one.</value>
	public string? PushServiceKey { get; set; }

	/// <summary>Gets or sets the service key of the Slack notification service.</summary>
	/// <value>The key, or <see langword="null"/> for the service registered without one.</value>
	public string? SlackServiceKey { get; set; }

	/// <summary>Gets or sets the service key of the Teams notification service.</summary>
	/// <value>The key, or <see langword="null"/> for the service registered without one.</value>
	public string? TeamsServiceKey { get; set; }

	/// <summary>Gets or sets the service key of the workflow connection services that the webhook steps use.</summary>
	/// <value>The key, or <see langword="null"/> for the services registered without one.</value>
	public string? WebhookServiceKey { get; set; }

	/// <summary>Gets or sets how often the levels of a group are repeated after the first pass.</summary>
	/// <value>The default is 3, which means four passes in all; from 0 to 10.</value>
	public int MaxRepeats { get; set; } = 3;

	/// <summary>Gets or sets how often one run may move an alert to another group.</summary>
	/// <value>The default is 5.</value>
	public int MaxReassignments { get; set; } = 5;

	/// <summary>Gets or sets how many people one level notifies at most.</summary>
	/// <value>The default is 50.</value>
	public int MaxRecipientsPerLevel { get; set; } = 50;

	/// <summary>Gets or sets the time limit of one send.</summary>
	/// <value>The default is 30 seconds.</value>
	public TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how long after a text message or call its delivery is checked.</summary>
	/// <value>The default is 2 minutes.</value>
	public TimeSpan DeliveryCheckAfter { get; set; } = TimeSpan.FromMinutes(2);

	/// <summary>Gets the workflows that automation rules may start.</summary>
	/// <value>The workflow names; empty by default, which runs none.</value>
	public IList<string> AllowedAutomationWorkflows { get; } = [];

	/// <summary>Gets or sets the largest alert data the alert service accepts.</summary>
	/// <value>The size in bytes; the default is 64 KiB.</value>
	public int MaxAlertDataBytes { get; set; } = 64 * 1024;

	/// <summary>Gets or sets the group that is notified when nobody acknowledged an alert.</summary>
	/// <value>The <see cref="Group.Id"/>, or <see langword="null"/>.</value>
	public Guid? FallbackGroupId { get; set; }

	/// <summary>Gets the channels on which the fallback group is notified.</summary>
	/// <value>The channels; empty by default.</value>
	public IList<NotificationType> FallbackChannels { get; } = [];

	/// <summary>Gets or sets a value indicating whether the host may start without a fallback group and channel.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	/// <remarks>It also lets the intake start without <see cref="OpsRotaPlusIntakeOptions.FailureAssignmentGroupId"/>.</remarks>
	public bool AllowNoFallbackGroup { get; set; }

	/// <summary>Gets or sets the point of the time to a deadline at which the warning is due, for targets that set none.</summary>
	/// <value>A percentage; the default is 75.</value>
	public int SlaWarnPercent { get; set; } = 75;

	/// <summary>Gets or sets the longest time between two looks at the deadline of an acknowledged alert.</summary>
	/// <value>The default is 5 minutes.</value>
	public TimeSpan SlaRecheckInterval { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the time limit of one call of the deadline source.</summary>
	/// <value>The default is 10 seconds.</value>
	public TimeSpan DeadlineSourceTimeout { get; set; } = TimeSpan.FromSeconds(10);

	/// <summary>Gets or sets how long the deadline source may stay silent before a hold is no longer honoured and people are told.</summary>
	/// <value>The default is 1 hour.</value>
	public TimeSpan SlaSourceStaleAfter { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets the severity of an alert that is opened without one.</summary>
	/// <value>The default is <see cref="AlertSeverity.High"/>.</value>
	public AlertSeverity DefaultSeverity { get; set; } = AlertSeverity.High;

	/// <summary>Gets the Slack channels that the step for a named target can post to.</summary>
	/// <value>Channel identifiers by target name, compared without case.</value>
	public IDictionary<string, string> SlackChannels { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
