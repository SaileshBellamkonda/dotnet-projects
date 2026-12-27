// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Stands in for the store and the channels of the escalation steps. It answers as the contract says: a page is refused
/// once the alert is closed, and closing marks only an open alert as unacknowledged.
/// </summary>
internal sealed class FakeEscalationSteps : IOpsRotaPlusEscalationSteps
{
	private volatile int _status = (int)AlertStatus.Open;

	public static Guid AlertId { get; } = Guid.Parse("00000000-0000-0000-0000-0000000000f1");

	public static Guid GroupId { get; } = Guid.Parse("00000000-0000-0000-0000-0000000000a0");

	public static Guid OtherGroupId { get; } = Guid.Parse("00000000-0000-0000-0000-0000000000b0");

	/// <summary>Gets the groups that have a channel of their own.</summary>
	public HashSet<Guid> GroupsWithChannel { get; } = [];

	/// <summary>Gets the group posts that were tried, failed ones included.</summary>
	public ConcurrentQueue<Guid> GroupPosts { get; } = [];

	/// <summary>Gets or sets a value indicating whether every group post fails.</summary>
	public bool GroupPostsFail { get; set; }

	/// <summary>Gets or sets the step that answers as for a run which a newer one replaced.</summary>
	public string? SupersededAt { get; set; }

	/// <summary>Gets or sets what every delivery check answers.</summary>
	public DeliveryOutcomeV1 Delivery { get; set; } = DeliveryOutcomeV1.Delivered;

	/// <summary>Gets the automations that the matching step answers.</summary>
	public List<AutomationMatchV1> Automations { get; } = [];

	/// <summary>Gets or sets a real matching step that answers in place of <see cref="Automations"/>.</summary>
	public Func<MatchAutomationRulesRequestV1, Task<IReadOnlyList<AutomationMatchV1>>>? Match { get; set; }

	/// <summary>Gets the delivery checks that were asked for.</summary>
	public ConcurrentQueue<CheckDeliveryRequestV1> Checks { get; } = [];

	/// <summary>Gets how often the fallback page was tried.</summary>
	public int FallbackAttempts { get; private set; }

	/// <summary>Gets or sets what the store holds, which a test changes the way the alert service would.</summary>
	public AlertStatus Status
	{
		get => (AlertStatus)_status;
		set => _status = (int)value;
	}

	/// <summary>Gets the levels of the policy, each with the users it notifies.</summary>
	public List<(EscalationLevelV1 Level, Guid[] UserIds)> Policy { get; } = [];

	/// <summary>Gets how often each named step still fails before it answers, as with a store that is down.</summary>
	public ConcurrentDictionary<string, int> Failures { get; } = [];

	/// <summary>Gets or sets the user whose page never ends until the attempt is cancelled.</summary>
	public Guid? HangsFor { get; set; }

	/// <summary>Gets or sets the user whose page fails every time.</summary>
	public Guid? RefusedFor { get; set; }

	/// <summary>Gets the users of every page that was tried, failed ones included.</summary>
	public ConcurrentQueue<Guid> Attempts { get; } = [];

	/// <summary>Gets the events that were recorded.</summary>
	public ConcurrentQueue<RecordAlertEventRequestV1> Events { get; } = [];

	/// <summary>Gets the pages that were sent, in order.</summary>
	public ConcurrentQueue<NotifyRecipientRequestV1> Pages { get; } = [];

	/// <summary>Gets the fallback pages that were asked for.</summary>
	public ConcurrentQueue<NotifyFallbackRequestV1> FallbackPages { get; } = [];

	/// <summary>Gets the run number of every call that writes or sends.</summary>
	public ConcurrentQueue<int> RunNumbers { get; } = [];

	private readonly List<(Guid GroupId, Guid MatrixId)> _groups = [];

	/// <summary>Adds a level that pages users by e-mail.</summary>
	/// <param name="level">The level number.</param>
	/// <param name="delay">How long the level is waited for.</param>
	/// <param name="userIds">The users the level pages; none for a level with nobody on shift.</param>
	public void AddLevel(int level, TimeSpan delay, params Guid[] userIds)
		=> Add(GroupId, level, delay, EscalationAction.Notify, null, NotificationType.Email, userIds);

	/// <summary>Adds a level that names a group, with the members it has.</summary>
	public void AddGroupLevel(int level, TimeSpan delay, NotificationType channel, Guid targetGroupId, params Guid[] members)
	{
		EscalationLevelV1 entry = new(Guid.NewGuid(), level, (int)delay.TotalSeconds, EscalationAction.Notify, null, targetGroupId, false, channel);
		_groups.Add((GroupId, entry.MatrixId));
		Policy.Add((entry, members));
	}

	/// <summary>Adds a level of any group that pages users on a channel.</summary>
	public void AddLevel(Guid groupId, int level, TimeSpan delay, NotificationType channel, params Guid[] userIds)
		=> Add(groupId, level, delay, EscalationAction.Notify, null, channel, userIds);

	/// <summary>Adds a level that hands the alert to another group.</summary>
	public void AddReassign(Guid groupId, int level, TimeSpan delay, Guid targetGroupId)
		=> Add(groupId, level, delay, EscalationAction.Reassign, targetGroupId, null, []);

	private void Add(Guid groupId, int level, TimeSpan delay, EscalationAction action, Guid? targetGroupId, NotificationType? channel, Guid[] userIds)
	{
		EscalationLevelV1 entry = new(Guid.NewGuid(), level, (int)delay.TotalSeconds, action, null, targetGroupId, action == EscalationAction.Notify, channel);
		_groups.Add((groupId, entry.MatrixId));
		Policy.Add((entry, userIds));
	}

	public Task<AlertStateV1> OpenAlertAsync(OpenAlertRequestV1 request, CancellationToken cancellationToken = default)
		=> Task.FromResult(State(request.RunNumber) with { Superseded = SupersededAt == nameof(OpenAlertAsync) });

	public Task<Guid?> AssignOnCallAsync(AssignOnCallRequestV1 request, CancellationToken cancellationToken = default)
	{
		RunNumbers.Enqueue(request.RunNumber);
		return Task.FromResult<Guid?>(null);
	}

	public Task<IReadOnlyList<EscalationLevelV1>> PlanLevelsAsync(PlanLevelsRequestV1 request, CancellationToken cancellationToken = default)
	{
		FailWhileDown(nameof(PlanLevelsAsync));
		return Task.FromResult<IReadOnlyList<EscalationLevelV1>>(
			[.. Policy.Select(entry => entry.Level).Where(level => _groups.Contains((request.AssignmentGroupId, level.MatrixId)))]);
	}

	public Task<ResolveRecipientsResultV1> ResolveRecipientsAsync(ResolveRecipientsRequestV1 request, CancellationToken cancellationToken = default)
	{
		RunNumbers.Enqueue(request.RunNumber);
		return Task.FromResult(new ResolveRecipientsResultV1([.. Policy.Where(entry => entry.Level.MatrixId == request.MatrixId).SelectMany(entry => entry.UserIds)], SupersededAt == nameof(ResolveRecipientsAsync)));
	}

	public async Task<NotifyRecipientResultV1> NotifyRecipientAsync(NotifyRecipientRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		RunNumbers.Enqueue(request.RunNumber);
		if (request.GroupId is { } groupId)
		{
			GroupPosts.Enqueue(groupId);

			if (!GroupsWithChannel.Contains(groupId))
			{
				return new NotifyRecipientResultV1(AlertNotificationOutcome.NoAddress, null);
			}

			if (GroupPostsFail)
			{
				throw new InvalidOperationException("The channel did not accept the post.");
			}

			Pages.Enqueue(request);
			return new NotifyRecipientResultV1(AlertNotificationOutcome.Sent, null);
		}

		Attempts.Enqueue(request.UserId!.Value);

		if (request.UserId == HangsFor)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
		}

		if (request.UserId == RefusedFor)
		{
			throw new InvalidOperationException("The provider did not accept the send.");
		}

		if (SupersededAt == nameof(NotifyRecipientAsync))
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.Superseded, null);
		}

		if (Status != AlertStatus.Open)
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.AlertClosed, null);
		}

		Pages.Enqueue(request);
		string? messageId = request.Channel is NotificationType.Sms or NotificationType.PhoneCall ? $"message-{request.UserId!.Value:N}" : null;
		return new NotifyRecipientResultV1(AlertNotificationOutcome.Sent, messageId);
	}

	public Task<NotifyFallbackResultV1> NotifyFallbackAsync(NotifyFallbackRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		RunNumbers.Enqueue(request.RunNumber);
		FallbackAttempts++;
		FailWhileDown(nameof(NotifyFallbackAsync));
		FallbackPages.Enqueue(request);
		return Task.FromResult(new NotifyFallbackResultV1(1));
	}

	public Task<DeliveryOutcomeV1> CheckDeliveryAsync(CheckDeliveryRequestV1 request, CancellationToken cancellationToken = default)
	{
		Checks.Enqueue(request);
		return Task.FromResult(Delivery);
	}

	public Task<AlertStateV1> CloseEscalationAsync(CloseEscalationRequestV1 request, CancellationToken cancellationToken = default)
	{
		FailWhileDown(nameof(CloseEscalationAsync));
		RunNumbers.Enqueue(request.RunNumber);
		if (SupersededAt == nameof(CloseEscalationAsync))
		{
			return Task.FromResult(State(request.RunNumber) with { Superseded = true });
		}

		Interlocked.CompareExchange(ref _status, (int)AlertStatus.Unacknowledged, (int)AlertStatus.Open);
		return Task.FromResult(State(request.RunNumber));
	}

	public Task<IReadOnlyList<AutomationMatchV1>> MatchAutomationRulesAsync(MatchAutomationRulesRequestV1 request, CancellationToken cancellationToken = default)
	{
		FailWhileDown(nameof(MatchAutomationRulesAsync));
		return Match is { } match ? match(request) : Task.FromResult<IReadOnlyList<AutomationMatchV1>>([.. Automations]);
	}

	public Task<DeadlineDecisionV1> EvaluateDeadlineAsync(EvaluateDeadlineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> Task.FromResult(new DeadlineDecisionV1(DeadlineActionV1.Stop, null, null));

	public Task<RemindAcknowledgerResultV1> RemindAcknowledgerAsync(RemindAcknowledgerRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> Task.FromResult(new RemindAcknowledgerResultV1(0, false));

	public Task<bool> ReopenForDeadlineAsync(ReopenForDeadlineRequestV1 request, CancellationToken cancellationToken = default)
		=> Task.FromResult(false);

	public Task<bool> RecordAlertEventAsync(RecordAlertEventRequestV1 request, CancellationToken cancellationToken = default)
	{
		FailWhileDown(nameof(RecordAlertEventAsync));
		RunNumbers.Enqueue(request.RunNumber);
		Events.Enqueue(request);
		return Task.FromResult(true);
	}

	private void FailWhileDown(string step)
	{
		if (Failures.TryGetValue(step, out int left) && left > 0)
		{
			Failures[step] = left - 1;
			throw new TimeoutException("The store is down.");
		}
	}

	// Every test runs one escalation run, so the alert always holds the number that asks.
	private AlertStateV1 State(int runNumber)
	{
		RunNumbers.Enqueue(runNumber);
		return new AlertStateV1(Status, GroupId, null, false);
	}
}
