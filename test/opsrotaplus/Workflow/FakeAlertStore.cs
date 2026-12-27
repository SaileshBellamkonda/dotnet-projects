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
					? alert with { Status = AlertStatus.Acknowledged }
					: alert)),
				["ResolveAsync"] = a => Task.FromResult(Change((Guid)a[0]!, alert => alert with { Status = AlertStatus.Resolved })),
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

	private AlertOpenResult CreateOrGet(AlertOpenRequest request, AlertSeverity defaultSeverity)
	{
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

			Alert alert = new()
			{
				Id = Guid.CreateVersion7(),
				AssignmentGroupId = request.AssignmentGroupId,
				DedupKey = request.DedupKey,
				Status = AlertStatus.Open,
				RunNumber = 1,
				Severity = request.Severity ?? defaultSeverity,
				Data = request.Data,
				OpenedAt = DateTime.UnixEpoch,
			};
			Alerts.Add(alert);
			return new AlertOpenResult { Alert = alert, Created = true };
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
