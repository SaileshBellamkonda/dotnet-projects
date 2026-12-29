// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Workflow.Escalation;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Keeps one alert per dedup key in memory and changes it as the contract of the alert store says.
/// </summary>
internal sealed class FakeAlertStore
{
	private readonly Lock _gate = new();
	private readonly HashSet<AlertNotificationKey> _sent = [];

	public FakeAlertStore()
		=> Store = ScriptedProxy.Create<IOpsRotaPlusAlertStore>(
			new Dictionary<string, Func<object?[], object?>>
			{
				["CreateOrGetAsync"] = a => Task.FromResult(CreateOrGet((AlertOpenRequest)a[0]!, (AlertSeverity)a[1]!)),
				["GetAsync"] = a => Task.FromResult(Find((Guid)a[0]!)),
				["AcknowledgeAsync"] = a => Task.FromResult(Change((Guid)a[0]!, alert => alert.Status is AlertStatus.Open or AlertStatus.Unacknowledged
					? alert with { Status = AlertStatus.Acknowledged, AcknowledgedAt = Now(), AcknowledgedBy = (AlertActor)a[1]! }
					: alert)),
				["SaveDeadlineAsync"] = a => Task.FromResult(ChangeRun((Guid)a[0]!, (int)a[1]!, alert => alert with { Deadline = (AlertDeadline)a[2]! })),
				["MarkDeadlineWarnedAsync"] = a => MarkWarnedAsync((Guid)a[0]!, (int)a[1]!, (DateTime)a[2]!),
				["ReopenForDeadlineAsync"] = a => Task.FromResult(Reopen((Guid)a[0]!, (int)a[1]!, (DateTime)a[2]!)),
				["GetNotifiedChannelsAsync"] = a => Task.FromResult(Reached((Guid)a[0]!, (Guid)a[1]!)),
				["ResolveAsync"] = a => ResolveAsync((Guid)a[0]!, (AlertActor)a[1]!),
				["MarkUnacknowledgedAsync"] = a => Task.FromResult(MarkUnacknowledged((Guid)a[0]!, (int)a[1]!)),
				["StartNewRunAsync"] = a => Task.FromResult(NewRun((Guid)a[0]!, (int)a[1]!, alert => alert with
				{
					Status = alert.Status == AlertStatus.Unacknowledged ? AlertStatus.Open : alert.Status,
				})),
				["ReassignAsync"] = a => Task.FromResult(NewRun((Guid)a[0]!, (int)a[2]!, alert => alert with
				{
					AssignmentGroupId = (Guid)a[1]!,
					Status = AlertStatus.Open,
				})),
				["SetTicketReferenceAsync"] = a => Task.FromResult(SetTicket((Guid)a[0]!, (string)a[1]!)),
				["AssignOnCallAsync"] = _ => Task.FromResult<Guid?>(null),
				["ClaimNotificationAsync"] = a => Task.FromResult(Claim((AlertNotificationKey)a[0]!)),
				["CompleteNotificationAsync"] = a => Complete((AlertNotificationKey)a[0]!),
				["AppendEventAsync"] = a => Append((AlertEvent)a[0]!),
			},
			out _);

	public IOpsRotaPlusAlertStore Store { get; }

	/// <summary>Gets the intake side of the same alerts.</summary>
	public IOpsRotaPlusAlertIntakeStore Intake => ScriptedProxy.Create<IOpsRotaPlusAlertIntakeStore>(
		new Dictionary<string, Func<object?[], object?>>
		{
			["FindOpenAsync"] = a => Task.FromResult(Latest((string)a[0]!, resolved: false)),
			["FindLastResolvedAsync"] = a =>
			{
				if (ResolvedReadFault is { } fault)
				{
					ResolvedReadFault = null;
					return Task.FromException<Alert?>(fault);
				}

				return Task.FromResult(Latest((string)a[0]!, resolved: true));
			},
			["UpdateDataAsync"] = a => UpdateDataAsync((Guid)a[0]!, (JsonNode)a[1]!, (JsonNode)a[2]!),
		},
		out _);

	/// <summary>Gets or sets what runs once before the next resolve, as a delivery that is applied at the same time.</summary>
	public Func<Task>? BeforeResolve { get; set; }

	/// <summary>Gets or sets what the next read of the last resolved alert throws.</summary>
	public Exception? ResolvedReadFault { get; set; }

	/// <summary>Gets or sets what runs once before the next data update.</summary>
	public Func<Task>? BeforeUpdate { get; set; }

	/// <summary>Gets or sets what a create or get throws, when it returns an exception.</summary>
	public Func<AlertOpenRequest, Exception?>? CreateFault { get; set; }

	/// <summary>Gets or sets the assignment groups that exist; an alert of another one is refused, as the database's key does.</summary>
	/// <value>Any group is taken when <see langword="null"/>.</value>
	public IReadOnlySet<Guid>? AssignmentGroups { get; set; }

	/// <summary>Gets or sets what the next warned mark waits for; a fault of it loses the mark.</summary>
	public TaskCompletionSource? MarkGate { get; set; }

	/// <summary>Gets how many warned marks were asked for.</summary>
	public int MarksAsked;

	/// <summary>Gets or sets the clock of the alert times.</summary>
	public TimeProvider Clock { get; set; } = TimeProvider.System;

	public List<Alert> Alerts { get; } = [];

	public List<AlertEvent> Events { get; } = [];

	/// <summary>Gets the severity the last report was to use when it named none.</summary>
	public AlertSeverity? DefaultSeverity { get; private set; }

	public Alert? Find(Guid id)
	{
		lock (_gate)
		{
			return Alerts.Find(alert => alert.Id == id);
		}
	}

	/// <summary>Sets the alert to a state that a test starts from.</summary>
	public void Set(Guid id, AlertStatus status)
		=> Change(id, alert => alert with { Status = status });

	private Alert? Latest(string dedupKey, bool resolved)
	{
		lock (_gate)
		{
			return Alerts.FindLast(alert => alert.DedupKey == dedupKey && (alert.Status == AlertStatus.Resolved) == resolved);
		}
	}

	private async Task<bool> UpdateDataAsync(Guid id, JsonNode expected, JsonNode data)
	{
		if (BeforeUpdate is { } first)
		{
			BeforeUpdate = null;
			await first().ConfigureAwait(false);
		}

		return UpdateData(id, expected, data);
	}

	private async Task<AlertStatus?> ResolveAsync(Guid id, AlertActor actor)
	{
		if (BeforeResolve is { } first)
		{
			BeforeResolve = null;
			await first().ConfigureAwait(false);
		}

		return Change(id, alert => alert with { Status = AlertStatus.Resolved, ResolvedBy = actor });
	}

	private bool UpdateData(Guid id, JsonNode expected, JsonNode data)
	{
		lock (_gate)
		{
			if (Find(id) is not { } alert || alert.Status == AlertStatus.Resolved
				|| !(JsonNode.DeepEquals(alert.Data, expected) || JsonNode.DeepEquals(alert.Data, data)))
			{
				return false;
			}

			_ = Change(id, current => current with { Data = data.DeepClone() });
			return true;
		}
	}

	private AlertOpenResult CreateOrGet(AlertOpenRequest request, AlertSeverity defaultSeverity)
	{
		if (CreateFault?.Invoke(request) is { } fault)
		{
			throw fault;
		}

		lock (_gate)
		{
			DefaultSeverity = defaultSeverity;
			int index = Alerts.FindIndex(alert => alert.DedupKey == request.DedupKey && alert.Status != AlertStatus.Resolved);

			if (index >= 0)
			{
				bool raised = request.Severity is { } named && named > Alerts[index].Severity;
				Alerts[index] = raised ? Alerts[index] with { Severity = request.Severity!.Value } : Alerts[index];
				return new AlertOpenResult { Alert = Alerts[index], Created = false, SeverityRaised = raised };
			}

			// The key is checked for a new row only: a report of an open alert is answered with it.
			if (AssignmentGroups is { } groups && !groups.Contains(request.AssignmentGroupId))
			{
				throw new InvalidOperationException("The alert names no assignment group.");
			}

			Alert alert = new()
			{
				Id = Guid.CreateVersion7(),
				AssignmentGroupId = request.AssignmentGroupId,
				DedupKey = request.DedupKey,
				Status = AlertStatus.Open,
				RunNumber = 1,
				Severity = request.Severity ?? defaultSeverity,
				Data = request.Data,
				TicketReference = request.TicketReference,
				OpenedAt = Now(),
			};
			Alerts.Add(alert);
			return new AlertOpenResult { Alert = alert, Created = true };
		}
	}

	// To the microsecond, as the store keeps times.
	private DateTime Now()
	{
		DateTime now = Clock.GetUtcNow().UtcDateTime;
		return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
	}

	private async Task<bool> MarkWarnedAsync(Guid id, int runNumber, DateTime deadline)
	{
		Interlocked.Increment(ref MarksAsked);

		if (MarkGate is { } gate)
		{
			MarkGate = null;
			await gate.Task.ConfigureAwait(false);
		}

		return ChangeRun(id, runNumber, alert => alert with { DeadlineWarnedFor = deadline });
	}

	private bool ChangeRun(Guid id, int runNumber, Func<Alert, Alert> change)
	{
		lock (_gate)
		{
			if (Find(id) is not { } alert || alert.RunNumber != runNumber || alert.Status == AlertStatus.Resolved)
			{
				return false;
			}

			_ = Change(id, change);
			return true;
		}
	}

	private bool Reopen(Guid id, int runNumber, DateTime deadline)
	{
		lock (_gate)
		{
			if (Find(id) is { Status: AlertStatus.Open } open && open.RunNumber == runNumber && open.DeadlineBreachedFor == deadline)
			{
				return true;
			}

			return Find(id) is { Status: AlertStatus.Acknowledged } alert
				&& alert.DeadlineBreachedFor != deadline
				&& ChangeRun(id, runNumber, current => current with
				{
					Status = AlertStatus.Open,
					AcknowledgedAt = null,
					AcknowledgedBy = null,
					DeadlineBreachedFor = deadline,
				});
		}
	}

	private IReadOnlyList<NotificationType> Reached(Guid alertId, Guid userId)
	{
		lock (_gate)
		{
			return [.. _sent.Where(key => key.AlertId == alertId && key.UserId == userId).Select(key => key.Channel).Distinct()];
		}
	}

	// Answers the status the alert had.
	private AlertStatus? Change(Guid id, Func<Alert, Alert> change)
	{
		lock (_gate)
		{
			int index = Alerts.FindIndex(alert => alert.Id == id);

			if (index < 0)
			{
				return null;
			}

			AlertStatus before = Alerts[index].Status;
			Alerts[index] = before == AlertStatus.Resolved ? Alerts[index] : change(Alerts[index]);
			return before;
		}
	}

	private Alert? MarkUnacknowledged(Guid id, int runNumber)
	{
		_ = Change(id, alert => alert.RunNumber == runNumber && alert.Status == AlertStatus.Open ? alert with { Status = AlertStatus.Unacknowledged } : alert);
		return Find(id);
	}

	private int? NewRun(Guid id, int expected, Func<Alert, Alert> change)
	{
		lock (_gate)
		{
			int index = Alerts.FindIndex(alert => alert.Id == id);

			if (index < 0 || Alerts[index].RunNumber != expected || Alerts[index].Status == AlertStatus.Resolved)
			{
				return null;
			}

			Alerts[index] = change(Alerts[index]) with { RunNumber = expected + 1 };
			return expected + 1;
		}
	}

	private bool SetTicket(Guid id, string reference)
	{
		AlertStatus? before = Change(id, alert => alert with { TicketReference = reference });
		return before is not null and not AlertStatus.Resolved;
	}

	private bool Claim(AlertNotificationKey key)
	{
		lock (_gate)
		{
			return !_sent.Contains(key);
		}
	}

	private Task Complete(AlertNotificationKey key)
	{
		lock (_gate)
		{
			_sent.Add(key);
			return Task.CompletedTask;
		}
	}

	private Task Append(AlertEvent entry)
	{
		lock (_gate)
		{
			Events.Add(entry);
			return Task.CompletedTask;
		}
	}
}
