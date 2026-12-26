// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// What happened to an alert.
/// </summary>
public enum AlertEventKind
{
	/// <summary>The alert was opened.</summary>
	Opened,

	/// <summary>The problem of an unresolved alert was reported again.</summary>
	Repeated,

	/// <summary>A repeated report raised the severity.</summary>
	SeverityRaised,

	/// <summary>A ticket reference was set on the alert.</summary>
	TicketLinked,

	/// <summary>The alert was acknowledged.</summary>
	Acknowledged,

	/// <summary>The alert was resolved.</summary>
	Resolved,

	/// <summary>The alert moved to another assignment group.</summary>
	Reassigned,

	/// <summary>The escalation ended and nobody had acknowledged the alert.</summary>
	Unacknowledged,

	/// <summary>The assignment group has no escalation level that applies.</summary>
	NoPolicy,

	/// <summary>An escalation level had nobody to notify.</summary>
	NoRecipient,

	/// <summary>A person was notified.</summary>
	Notified,

	/// <summary>A notification could not be sent.</summary>
	NotificationFailed,

	/// <summary>The provider reported later that a text message or call did not get through.</summary>
	DeliveryFailed,

	/// <summary>Nobody in the fallback group could be reached.</summary>
	FallbackUnreached,

	/// <summary>Escalation levels stopped moving the alert between groups, because of a loop or the limit.</summary>
	ReassignmentStopped,

	/// <summary>The condition of an escalation level or automation rule could not be evaluated.</summary>
	ConditionInvalid,

	/// <summary>An automation workflow was started.</summary>
	AutomationStarted,

	/// <summary>An automation workflow failed.</summary>
	AutomationFailed,

	/// <summary>An automation rule names a workflow that is not allowed, so it was not started.</summary>
	AutomationNotAllowed,

	/// <summary>An automation rule uses a tool that is not supported, so it was not run.</summary>
	AutomationUnsupported,

	/// <summary>The deadline of the alert changed.</summary>
	DeadlineChanged,

	/// <summary>The deadline warning was due.</summary>
	DeadlineReminder,

	/// <summary>The deadline passed.</summary>
	DeadlinePassed,

	/// <summary>The deadline source did not answer for too long.</summary>
	DeadlineSourceUnavailable
}
