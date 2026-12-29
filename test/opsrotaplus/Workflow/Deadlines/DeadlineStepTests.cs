// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.OpsRotaPlus.Workflow.Internal;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Deadlines;

/// <summary>
/// The step around the deadline rules: how it asks the source, what it stores and records, and whom it tells when the
/// source stays silent. Times are minutes after the alert was opened; the table deadline is 100.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeadlineStepTests : IDisposable
{
	private const int RUN = 2;
	private const int PLAN = 3;

	private static readonly Guid AlertId = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly Guid GroupId = Guid.Parse("00000000-0000-0000-0000-0000000000a0");
	private static readonly Guid FallbackId = Guid.Parse("00000000-0000-0000-0000-0000000000c0");
	private static readonly Guid Acknowledger = Guid.Parse("00000000-0000-0000-0000-000000000002");
	private static readonly Guid Member = Guid.Parse("00000000-0000-0000-0000-000000000003");
	private static readonly DateTime Opened = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private readonly FakeProviders _providers = new();
	private readonly StubSource _source = new();
	private readonly List<AlertDeadline> _saved = [];
	private readonly List<AlertEvent> _events = [];
	private readonly HashSet<AlertNotificationKey> _sent = [];
	private readonly Lines _log = new();
	private readonly List<DateTime> _warned = [];
	private readonly List<(Guid, int, DateTime)> _reopened = [];
	private readonly List<NotificationType> _reached = [NotificationType.Email];
	private readonly OpsRotaPlusStepsOptions _options = new() { FallbackGroupId = FallbackId };
	private ServiceProvider? _provider;
	private bool _acknowledgerActive = true;

	private Alert _alert = new()
	{
		Id = AlertId,
		AssignmentGroupId = GroupId,
		DedupKey = "disk-full",
		Status = AlertStatus.Acknowledged,
		RunNumber = RUN,
		Severity = AlertSeverity.High,
		Data = new JsonObject(),
		TicketReference = "INC-1",
		OpenedAt = Opened,
		AcknowledgedAt = Opened.AddMinutes(10),
		AcknowledgedBy = new AlertActor { UserId = Acknowledger, Name = "Jane Roe" },
	};

	public DeadlineStepTests() => _options.FallbackChannels.Add(NotificationType.Email);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _provider?.Dispose();

	[Fact]
	public async Task Evaluate_FirstTime_StoresTheDeadlineAndRecordsItOnce()
	{
		_source.Answer = _ => Task.FromResult<AlertTicketDeadline?>(new AlertTicketDeadline { ResolveBy = Opened.AddMinutes(200) });
		OpsRotaPlusEscalationSteps steps = Steps();

		DeadlineDecisionV1 first = await EvaluateAsync(steps, 20);
		await EvaluateAsync(steps, 25);

		Assert.Equal(new DeadlineDecisionV1(DeadlineActionV1.Wait, Opened.AddMinutes(200), Opened.AddMinutes(25)), first);
		Assert.Equal("INC-1", _source.Asked[0]);
		Assert.Equal(Opened.AddMinutes(25), _saved[^1].SourceAnsweredAt);
		AlertEvent changed = Assert.Single(_events);
		Assert.Equal((AlertEventKind.DeadlineChanged, RUN, "Ticket"), (changed.Kind, changed.RunNumber, changed.Detail));
	}

	[Theory]
	[InlineData("no source")]
	[InlineData("no reference")]
	public async Task Evaluate_NothingToAsk_UsesTheTable(string missing)
	{
		if (missing == "no reference")
		{
			_alert = _alert with { TicketReference = null };
		}

		DeadlineDecisionV1 decision = await EvaluateAsync(Steps(withSource: missing != "no source"), 20);

		Assert.Equal(Opened.AddMinutes(100), decision.Deadline);
		Assert.Empty(_source.Asked);
		Assert.Equal("SlaTarget", Assert.Single(_events).Detail);
	}

	// A source that throws, or does not answer within its time even when it ignores the token, is unavailable.
	[Theory]
	[InlineData("throws")]
	[InlineData("hangs")]
	public async Task Evaluate_SourceThatFails_KeepsTheStoredDeadlineAndKeepsItsTextOut(string how)
	{
		AlertDeadline stored = new() { ResolveBy = Opened.AddMinutes(200), Origin = AlertDeadlineOrigin.Ticket, SourceAnsweredAt = Opened.AddMinutes(15) };
		_alert = _alert with { Deadline = stored };
		_options.DeadlineSourceTimeout = TimeSpan.FromMilliseconds(100);
		TaskCompletionSource<AlertTicketDeadline?> never = new();
		_source.Answer = how == "throws"
			? _ => throw new InvalidOperationException("password=secret at https://tickets.example")
			: _ => never.Task;

		DeadlineDecisionV1 decision = await EvaluateAsync(Steps(), 20);

		Assert.Equal((DeadlineActionV1.Wait, Opened.AddMinutes(200)), (decision.Action, decision.Deadline!.Value));
		Assert.Empty(_saved);
		Assert.Empty(_events);
		Assert.Contains(AlertId.ToString(), Assert.Single(_log.All), StringComparison.Ordinal);
		Assert.DoesNotContain("secret", _log.All[0], StringComparison.Ordinal);
	}

	[Fact]
	public async Task Evaluate_CancelledWhileAskingTheSource_IsCancelledAndNotUnavailable()
	{
		using CancellationTokenSource cancelled = CancellationTokenSource.CreateLinkedTokenSource(Token);
		TaskCompletionSource<AlertTicketDeadline?> never = new();
		_source.Answer = async _ =>
		{
			await cancelled.CancelAsync().ConfigureAwait(false);
			return await never.Task.ConfigureAwait(false);
		};

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => Steps().EvaluateDeadlineAsync(new EvaluateDeadlineRequestV1(AlertId, RUN, PLAN, Opened.AddMinutes(20)), null, cancelled.Token));

		Assert.Empty(_saved);
	}

	[Fact]
	public async Task Evaluate_AnotherRunNumber_IsSupersededAndAsksNobody()
	{
		_alert = _alert with { RunNumber = RUN + 1 };

		DeadlineDecisionV1 decision = await EvaluateAsync(Steps(), 20);

		Assert.Equal(new DeadlineDecisionV1(DeadlineActionV1.Superseded, null, null), decision);
		Assert.Empty(_source.Asked);
		Assert.Empty(_saved);
	}

	[Fact]
	public async Task Evaluate_ResolvedAlert_StopsAndAsksNobody()
	{
		_alert = _alert with { Status = AlertStatus.Resolved };

		DeadlineDecisionV1 decision = await EvaluateAsync(Steps(), 150);

		Assert.Equal(DeadlineActionV1.Stop, decision.Action);
		Assert.Empty(_source.Asked);
		Assert.Empty(_saved);
	}

	// The acknowledger on the channel that reached them, the fallback group on its own; once, however often evaluated.
	[Fact]
	public async Task Evaluate_SourceSilentTooLong_TellsTheAcknowledgerAndTheFallbackGroupOnce()
	{
		_source.Answer = _ => throw new TimeoutException();
		_reached.Clear();
		_reached.Add(NotificationType.Sms);
		OpsRotaPlusEscalationSteps steps = Steps();

		await EvaluateAsync(steps, 70);
		await EvaluateAsync(steps, 75);

		AlertEvent unavailable = Assert.Single(_events, entry => entry.Kind == AlertEventKind.DeadlineSourceUnavailable);
		Assert.Equal((RUN, (string?)null), (unavailable.RunNumber, unavailable.Detail));
		Assert.Equal(
			[(NotificationType.Email, $"address-of-{Member:N}"), (NotificationType.Sms, $"address-of-{Acknowledger:N}")],
			_providers.Sent.Select(sent => (sent.Channel, sent.Address)).OrderBy(sent => sent.Channel));
		Assert.All(_providers.Sent, sent => Assert.Contains("deadline cannot be read", sent.Text, StringComparison.Ordinal));
		Assert.All(_sent, key => Assert.Equal(
			(AlertNotificationPurpose.Notice, RUN, PLAN, 0),
			(key.Occurrence.Purpose, key.Occurrence.RunNumber, key.Occurrence.PlanNumber, key.Occurrence.Level)));
	}

	// The acknowledger is in the fallback group and is told once, which must not look like an earlier notice.
	[Fact]
	public async Task Evaluate_SilentSource_AcknowledgerInTheFallbackGroup_IsStillRecorded()
	{
		_source.Answer = _ => throw new TimeoutException();
		_alert = _alert with { AcknowledgedBy = new AlertActor { UserId = Member, Name = "Jane Roe" } };

		await EvaluateAsync(Steps(), 70);

		Assert.Single(_providers.Sent);
		Assert.Single(_events, entry => entry.Kind == AlertEventKind.DeadlineSourceUnavailable);
	}

	[Theory]
	[InlineData("never reached")]
	[InlineData("inactive")]
	public async Task Evaluate_SilentSource_ChoosesTheAcknowledgersChannels(string how)
	{
		_source.Answer = _ => throw new TimeoutException();
		_reached.Clear();
		_acknowledgerActive = how != "inactive";

		await EvaluateAsync(Steps(), 70);

		// Never reached: the channel of the first level. Not active: only the fallback group.
		string[] addresses = how == "inactive" ? [$"address-of-{Member:N}"] : [$"address-of-{Acknowledger:N}", $"address-of-{Member:N}"];
		Assert.Equal(addresses.Order(), _providers.Sent.Select(sent => sent.Address).Order());
		Assert.Contains(_providers.Sent, sent => how == "inactive" || sent.Channel == NotificationType.PushNotification);
	}

	// A notice that cannot be sent must not stop the deadline from being watched; the next evaluation tries it again.
	[Fact]
	public async Task Evaluate_NoticeThatFails_StillDecidesAndIsTriedAgain()
	{
		_source.Answer = _ => throw new TimeoutException();
		_providers.Accepts = false;
		OpsRotaPlusEscalationSteps steps = Steps();

		DeadlineDecisionV1 decision = await EvaluateAsync(steps, 70);
		Assert.DoesNotContain(_events, entry => entry.Kind == AlertEventKind.DeadlineSourceUnavailable);
		_providers.Accepts = true;
		await EvaluateAsync(steps, 75);
		await EvaluateAsync(steps, 80);
		Assert.Single(_events, entry => entry.Kind == AlertEventKind.DeadlineSourceUnavailable);

		Assert.Equal(DeadlineActionV1.Wait, decision.Action);
		Assert.Equal(2, _sent.Count);
	}

	// On the channels that reached the acknowledger, marked only after the send.
	[Fact]
	public async Task Remind_SendsOnTheChannelsThatReachedTheAcknowledgerThenMarks()
	{
		_reached.Add(NotificationType.Sms);
		OpsRotaPlusEscalationSteps steps = Steps();

		RemindAcknowledgerResultV1 result = await RemindAsync(steps);

		Assert.Equal(new RemindAcknowledgerResultV1(2, false), result);
		Assert.Equal([NotificationType.Email, NotificationType.Sms], _providers.Sent.Select(sent => sent.Channel).Order());
		Assert.All(_providers.Sent, sent => Assert.Contains("deadline reminder", sent.Text, StringComparison.Ordinal));
		Assert.All(_sent, key => Assert.Equal(
			(AlertNotificationPurpose.Reminder, (DateTime?)Opened.AddMinutes(100), Acknowledger),
			(key.Occurrence.Purpose, key.Occurrence.Deadline, key.UserId!.Value)));
		Assert.Equal(Opened.AddMinutes(100), Assert.Single(_warned));
	}

	[Fact]
	public async Task Remind_SendThatFails_ThrowsAndDoesNotMark()
	{
		_providers.Accepts = false;

		await Assert.ThrowsAsync<NotificationFailedException>(() => RemindAsync(Steps()));

		Assert.Empty(_warned);
	}

	[Theory]
	[InlineData("inactive")]
	[InlineData("unknown")]
	public async Task Remind_WithoutAKnownActiveUser_GoesToTheFallbackGroup(string how)
	{
		_acknowledgerActive = how != "inactive";
		_alert = how == "unknown" ? _alert with { AcknowledgedBy = new AlertActor { Name = "A caller" } } : _alert;

		RemindAcknowledgerResultV1 result = await RemindAsync(Steps());

		Assert.Equal(1, result.Notified);
		Assert.Equal($"address-of-{Member:N}", Assert.Single(_providers.Sent).Address);
		Assert.Single(_warned);
	}

	[Theory]
	[InlineData(AlertStatus.Open)]
	[InlineData(AlertStatus.Resolved)]
	public async Task Remind_AlertNoLongerAcknowledged_SendsNothing(AlertStatus status)
	{
		_alert = _alert with { Status = status };

		RemindAcknowledgerResultV1 result = await RemindAsync(Steps());

		Assert.Equal(new RemindAcknowledgerResultV1(0, false), result);
		Assert.Empty(_providers.Sent);
		Assert.Empty(_warned);
	}

	[Fact]
	public async Task Remind_WarnedAlready_SendsNothing()
	{
		_alert = _alert with { DeadlineWarnedFor = Opened.AddMinutes(100) };

		await RemindAsync(Steps());

		Assert.Empty(_providers.Sent);
	}

	[Fact]
	public async Task Remind_AnotherRunNumber_IsSuperseded()
	{
		_alert = _alert with { RunNumber = RUN + 1 };

		Assert.True((await RemindAsync(Steps())).Superseded);
		Assert.Empty(_providers.Sent);
	}

	[Fact]
	public async Task Reopen_AsksTheStoreForThisRunAndDeadline()
	{
		bool reopened = await Steps().ReopenForDeadlineAsync(new ReopenForDeadlineRequestV1(AlertId, RUN, Opened.AddMinutes(100)), Token);

		Assert.True(reopened);
		Assert.Equal((AlertId, RUN, Opened.AddMinutes(100)), Assert.Single(_reopened));
	}

	private static Task<RemindAcknowledgerResultV1> RemindAsync(OpsRotaPlusEscalationSteps steps)
		=> steps.RemindAcknowledgerAsync(new RemindAcknowledgerRequestV1(AlertId, RUN, PLAN, Opened.AddMinutes(100)), null, Token);

	private static Task<DeadlineDecisionV1> EvaluateAsync(OpsRotaPlusEscalationSteps steps, int minute)
		=> steps.EvaluateDeadlineAsync(new EvaluateDeadlineRequestV1(AlertId, RUN, PLAN, Opened.AddMinutes(minute)), null, Token);

	private OpsRotaPlusEscalationSteps Steps(bool withSource = true)
	{
		ServiceCollection services = new();
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(_providers);
		services.AddSingleton<IOpsRotaPlusSmsNotificationService>(_providers);
		services.AddSingleton<IOpsRotaPlusPushNotificationService>(_providers);
		_provider = services.BuildServiceProvider();
		IOptions<OpsRotaPlusStepsOptions> options = Options.Create(_options);
		Resolver resolver = new();

		return new OpsRotaPlusEscalationSteps(
			ScriptedProxy.Create<IOpsRotaPlusDataOperations>(Data(), out _),
			ScriptedProxy.Create<IOpsRotaPlusAlertStore>(Store(), out _),
			ScriptedProxy.Create<IOpsRotaPlusSlaStore>(SlaStore(), out _),
			new OpsRotaPlusMessageComposer(),
			new EscalationSender(_provider, resolver, new WebhookConnectionSender(_provider, options), options),
			options,
			_log,
			withSource ? _source : null);
	}

	private static Dictionary<string, Func<object?[], object?>> SlaStore() => new()
	{
		["FindActiveAsync"] = arguments => Task.FromResult<SlaTarget?>(new SlaTarget
		{
			Id = Guid.NewGuid(),
			AssignmentGroupId = (Guid)arguments[0]!,
			Severity = (AlertSeverity)arguments[1]!,
			ResolveMinutes = 100,
			IsActive = true,
			CreatedAt = Opened,
			UpdatedAt = Opened,
		}),
	};

	private Dictionary<string, Func<object?[], object?>> Store() => new()
	{
		["GetAsync"] = _ => Task.FromResult<Alert?>(_alert),
		["SaveDeadlineAsync"] = arguments =>
		{
			AlertDeadline deadline = (AlertDeadline)arguments[2]!;
			_saved.Add(deadline);
			_alert = _alert with { Deadline = deadline };
			return Task.FromResult(true);
		},
		["AppendEventAsync"] = arguments =>
		{
			_events.Add((AlertEvent)arguments[0]!);
			return Task.CompletedTask;
		},
		["MarkDeadlineWarnedAsync"] = arguments =>
		{
			_warned.Add((DateTime)arguments[2]!);
			return Task.FromResult(true);
		},
		["ReopenForDeadlineAsync"] = arguments =>
		{
			_reopened.Add(((Guid)arguments[0]!, (int)arguments[1]!, (DateTime)arguments[2]!));
			return Task.FromResult(true);
		},
		["GetNotifiedChannelsAsync"] = _ => Task.FromResult<IReadOnlyList<NotificationType>>([.. _reached]),
		["ClaimNotificationAsync"] = arguments => Task.FromResult(!_sent.Contains((AlertNotificationKey)arguments[0]!)),
		["CompleteNotificationAsync"] = arguments =>
		{
			_sent.Add((AlertNotificationKey)arguments[0]!);
			return Task.CompletedTask;
		},
	};

	private Dictionary<string, Func<object?[], object?>> Data() => new()
	{
		["GetUserByIdAsync"] = arguments => Task.FromResult<User?>(NewUser((Guid)arguments[0]!, _acknowledgerActive)),
		["GetActiveUsersInGroupAsync"] = _ => Task.FromResult<IReadOnlyList<User>>([NewUser(Member, true)]),
		["GetEscalationMatricesByAssignmentGroupIdAsync"] = _ => Task.FromResult<IReadOnlyList<EscalationMatrix>>(
			[Level(2, NotificationType.Email), Level(1, NotificationType.PushNotification)]),
	};

	private static EscalationMatrix Level(int level, NotificationType channel) => new()
	{
		Id = Guid.NewGuid(),
		AssignmentGroupId = GroupId,
		Level = level,
		DelaySeconds = 60,
		Action = EscalationAction.Notify,
		NotificationType = channel,
		Conditions = new JsonObject(),
		IsActive = true,
		CreatedAt = Opened,
		UpdatedAt = Opened,
	};

	private static User NewUser(Guid id, bool isActive) => new()
	{
		Id = id,
		UserId = "someone",
		Email = "person@example.com",
		Metadata = new JsonObject(),
		IsActive = isActive,
		CreatedAt = Opened,
		UpdatedAt = Opened,
	};

	private sealed class StubSource : IOpsRotaPlusAlertDeadlineSource
	{
		public List<string> Asked { get; } = [];

		public Func<CancellationToken, Task<AlertTicketDeadline?>> Answer { get; set; } = _ => Task.FromResult<AlertTicketDeadline?>(null);

		public Task<AlertTicketDeadline?> GetAsync(string ticketReference, CancellationToken cancellationToken = default)
		{
			Asked.Add(ticketReference);
			return Answer(cancellationToken);
		}
	}

	private sealed class Resolver : IOpsRotaPlusContactResolver
	{
		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult<string?>($"address-of-{userId:N}");

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult<string?>(null);
	}

	// Every message a step logs, with the text of a logged exception.
	private sealed class Lines : ILogger<OpsRotaPlusEscalationSteps>
	{
		public List<string> All { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			lock (All)
			{
				All.Add($"{formatter(state, exception)} {exception}");
			}
		}
	}
}
