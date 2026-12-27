// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines the steps of the escalation of an alert.
/// </summary>
/// <remarks>
/// <para>
/// Inputs and results carry ids, numbers and fixed text only. Phone numbers, e-mail addresses, URLs, alert data and actor names
/// are looked up inside the steps, so they never enter workflow history.
/// </para>
/// <para>
/// Every step that writes or sends takes the run number of the escalation, so that a run which a newer one replaced does no harm.
/// </para>
/// </remarks>
public interface IOpsRotaPlusEscalationSteps
{
	/// <summary>
	/// Reads the alert that an escalation starts for.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the alert is now.</returns>
	[Step(Name = "OpsRotaPlus/OpenAlert", Version = "V1", Label = "Open an alert",
		Description = "Reads the alert that an escalation starts for.", ConnectionsMarked = true)]
	Task<AlertStateV1> OpenAlertAsync(OpenAlertRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Assigns the person on call of a group to an alert.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the id of the assigned user, or <see langword="null"/> when nobody is on shift or the run is superseded.</returns>
	[Step(Name = "OpsRotaPlus/AssignOnCall", Version = "V1", Label = "Assign the person on call",
		Description = "Assigns the person on call of a group to an alert.", ConnectionsMarked = true)]
	Task<Guid?> AssignOnCallAsync(AssignOnCallRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the escalation levels of a group that apply to an alert.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the levels in the order they are used, empty when the group has no policy for the alert.</returns>
	[Step(Name = "OpsRotaPlus/PlanLevels", Version = "V1", Label = "Plan the escalation levels",
		Description = "Finds the escalation levels of a group that apply to an alert.", ConnectionsMarked = true)]
	Task<IReadOnlyList<EscalationLevelV1>> PlanLevelsAsync(PlanLevelsRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the users that an escalation level notifies.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the users to notify.</returns>
	[Step(Name = "OpsRotaPlus/ResolveRecipients", Version = "V1", Label = "Find who a level notifies",
		Description = "Finds the users that an escalation level notifies.", ConnectionsMarked = true)]
	Task<ResolveRecipientsResultV1> ResolveRecipientsAsync(ResolveRecipientsRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Pages one user about an alert on one channel.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The step context, which the engine fills and history does not hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what happened.</returns>
	[Step(Name = "OpsRotaPlus/NotifyRecipient", Version = "V1", Label = "Page a user",
		Description = "Pages one user about an alert on one channel.", ConnectionsMarked = true)]
	Task<NotifyRecipientResultV1> NotifyRecipientAsync(NotifyRecipientRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Pages the fallback group about an alert that nobody acknowledged.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The step context, which the engine fills and history does not hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns how many pages were sent.</returns>
	[Step(Name = "OpsRotaPlus/NotifyFallback", Version = "V1", Label = "Page the fallback group",
		Description = "Pages the fallback group about an alert that nobody acknowledged.", ConnectionsMarked = true)]
	Task<NotifyFallbackResultV1> NotifyFallbackAsync(NotifyFallbackRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Asks the provider whether a text message or call arrived.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the provider reports.</returns>
	[Step(Name = "OpsRotaPlus/CheckDelivery", Version = "V1", Label = "Check the delivery of a page",
		Description = "Asks the provider whether a text message or call arrived.", ConnectionsMarked = true)]
	Task<DeliveryOutcomeV1> CheckDeliveryAsync(CheckDeliveryRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Marks an alert that is still open as unacknowledged and reads what it is now.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the alert is now.</returns>
	[Step(Name = "OpsRotaPlus/CloseEscalation", Version = "V1", Label = "Close an escalation",
		Description = "Marks an alert that is still open as unacknowledged and reads what it is now.", ConnectionsMarked = true)]
	Task<AlertStateV1> CloseEscalationAsync(CloseEscalationRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the allowed automation workflows of the rules that match an alert.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the workflows to start, empty when the run is superseded.</returns>
	[Step(Name = "OpsRotaPlus/MatchAutomationRules", Version = "V1", Label = "Find automations for an alert",
		Description = "Finds the allowed automation workflows of the rules that match an alert.", ConnectionsMarked = true)]
	Task<IReadOnlyList<AutomationMatchV1>> MatchAutomationRulesAsync(MatchAutomationRulesRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Decides whether to wait, remind, escalate again or stop.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The step context, which the engine fills and history does not hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what to do next and when to wake.</returns>
	[Step(Name = "OpsRotaPlus/EvaluateDeadline", Version = "V1", Label = "Evaluate a deadline",
		Description = "Decides whether to wait, remind, escalate again or stop.", ConnectionsMarked = true)]
	Task<DeadlineDecisionV1> EvaluateDeadlineAsync(EvaluateDeadlineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reminds the person who acknowledged an alert of its deadline.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The step context, which the engine fills and history does not hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns how many reminders were sent.</returns>
	[Step(Name = "OpsRotaPlus/RemindAcknowledger", Version = "V1", Label = "Remind the acknowledger",
		Description = "Reminds the person who acknowledged an alert of its deadline.", ConnectionsMarked = true)]
	Task<RemindAcknowledgerResultV1> RemindAcknowledgerAsync(RemindAcknowledgerRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reopens an acknowledged alert whose deadline passed.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the alert was reopened by this call.</returns>
	[Step(Name = "OpsRotaPlus/ReopenForDeadline", Version = "V1", Label = "Reopen an alert",
		Description = "Reopens an acknowledged alert whose deadline passed.", ConnectionsMarked = true)]
	Task<bool> ReopenForDeadlineAsync(ReopenForDeadlineRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Adds an event to the history of an alert.
	/// </summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the event was recorded, <see langword="false"/> when the run is superseded.</returns>
	[Step(Name = "OpsRotaPlus/RecordAlertEvent", Version = "V1", Label = "Record an alert event",
		Description = "Adds an event to the history of an alert.", ConnectionsMarked = true)]
	Task<bool> RecordAlertEventAsync(RecordAlertEventRequestV1 request, CancellationToken cancellationToken = default);
}
