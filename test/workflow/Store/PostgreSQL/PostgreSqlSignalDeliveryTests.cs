// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// When the store's notifications leave: after the write has committed, from the store and not from the transaction, through
/// the real transport, in the order they were raised. A raw listener on the hub's three channels is the witness, and a
/// transport that waits on a gate or fails on request stands where the store sends.
/// </summary>
/// <remarks>
/// A listener that has drained up to a sentinel sent after a write has seen everything that write committed (notifications
/// reach a listener in commit order), so an empty drain says that the write itself sent nothing.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed class PostgreSqlSignalDeliveryTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string START_PAYLOAD = """{"eventType":"ExecutionStarted"}""";

	private const string FAILURE_METRIC = "workflow.store.postgresql.signal.send.failure.count";

	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(30);

	private readonly string _hub = $"signal-delivery-{Guid.NewGuid():N}";

	private readonly TestTransport _transport = new(fixture.DataSource);

	private readonly RecordingLogger _logger = new();

	private PostgreSqlWorkflowStore _store = null!;

	private RawListener _listener = null!;

	private IWorkflowStore Store => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new() { HubName = _hub, EnableListenNotify = false };
		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), _logger) { SignalTransport = _transport };
		await _store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		_listener = await RawListener.StartAsync(fixture, _hub, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_transport.Fails = false;
		_transport.Release();
		await _listener.DisposeAsync().ConfigureAwait(false);
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Theory]
	[InlineData("create")]
	[InlineData("checkpoint")]
	[InlineData("claim-step")]
	[InlineData("complete-step")]
	[InlineData("abandon-step")]
	[InlineData("send")]
	[InlineData("resolve-approval")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWrite_SendsNothingItself_AndItsSignalsLeaveAfterTheCommit(string write)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(Func<Task> act, string[] expected) = await ArrangeAsync(write, ct).ConfigureAwait(true);
		await SettleAsync(ct).ConfigureAwait(true);
		_transport.Hold();
		int attempts = _transport.Attempts;

		await act().ConfigureAwait(true);

		// The write has returned, so it has committed. The send that follows it is held, and the database has sent nothing yet.
		Assert.Empty(await _listener.DrainAsync(ct).ConfigureAwait(true));
		await WaitUntilAsync(() => _transport.Attempts > attempts, ct).ConfigureAwait(true);

		_transport.Release();
		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		Assert.Equal(expected, await _listener.DrainAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADecisionTheStoreRefuses_AndAStaleAbandon_SendNothingAtAll()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(Func<Task> abandonWithAStaleToken, _) = await ArrangeAsync("abandon-stale", ct).ConfigureAwait(true);
		await SettleAsync(ct).ConfigureAwait(true);
		int attempts = _transport.Attempts;

		await abandonWithAStaleToken().ConfigureAwait(true);
		WorkflowApprovalResolveResult refused = await ((IWorkflowApprovalStore)_store).ResolveApprovalAsync(
			Resolution("no-such-approval", "instance"), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalResolveResult.NotFound, refused);
		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		Assert.Empty(await _listener.DrainAsync(ct).ConfigureAwait(true));
		Assert.Equal(attempts, _transport.Attempts);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalsRaisedWhileASendRuns_LeaveTogether_InTheOrderRaised_EqualOnesOnce()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await SettleAsync(ct).ConfigureAwait(true);
		_transport.Hold();

		await CreateAsync("first", ct).ConfigureAwait(true);
		await WaitUntilAsync(() => _transport.Attempts == 1, ct).ConfigureAwait(true);
		await CreateAsync("second", ct).ConfigureAwait(true);
		await CreateAsync("third", ct).ConfigureAwait(true);
		await Store.SendMessagesAsync([Message("fourth"), Message("fourth")], ct).ConfigureAwait(true);
		_transport.Release();
		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);

		// Through the real transport: its statement keeps the order of the arrays, and PostgreSQL delivers a
		// transaction's notifications in the order they were sent.
		string[] arrived = await _listener.DrainInOrderAsync(ct).ConfigureAwait(true);
		Assert.Equal(
			[
				"work:first",
				$"change:{await PayloadAsync("first", "first-exec", "Created", ct).ConfigureAwait(true)}",
				"work:second",
				$"change:{await PayloadAsync("second", "second-exec", "Created", ct).ConfigureAwait(true)}",
				"work:third",
				$"change:{await PayloadAsync("third", "third-exec", "Created", ct).ConfigureAwait(true)}",
				"work:fourth",
			],
			arrived);
		Assert.Equal(2, _transport.Sent.Count);
		Assert.Equal(5, _transport.Sent[1].Length);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryWriteSucceeds_WhileEverySendFails_AndWatchersAreToldToReadOnceSendsWork()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using MeasurementRecorder failures = new(FAILURE_METRIC);
		IAsyncEnumerator<WorkflowChange> watch = ((IWorkflowChangeFeed)_store).WatchAsync(new WorkflowChangeFilter(), ct).GetAsyncEnumerator(ct);
		await using (watch.ConfigureAwait(true))
		{
			Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
			_transport.Fails = true;

			WorkflowClaim claim = await CreateAndClaimAsync("failing", ct).ConfigureAwait(true);
			await CheckpointAsync(claim, scheduleStep: true, ct: ct).ConfigureAwait(true);
			StepClaim? step = await Store.TryClaimStepAsync(_wait, ct).ConfigureAwait(true);

			Assert.NotNull(step);
			Assert.Empty(await _listener.DrainAsync(ct).ConfigureAwait(true));
			await WaitUntilAsync(() => failures.Total > 0 && _logger.Warnings > 0, ct).ConfigureAwait(true);

			_transport.Fails = false;
			WorkflowChange next = await NextAsync(watch).ConfigureAwait(true);

			Assert.Equal(WorkflowChangeKind.ResyncRequired, next.Kind);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stop_WaitsForTheSignalsThatWait_AndSendsThem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await SettleAsync(ct).ConfigureAwait(true);
		_transport.Hold();
		await CreateAsync("stopping", ct).ConfigureAwait(true);

		Task stop = _store.StopAsync(isForced: false, ct);
		await Task.Delay(TimeSpan.FromMilliseconds(300), ct).ConfigureAwait(true);

		Assert.False(stop.IsCompleted);
		_transport.Release();
		await stop.ConfigureAwait(true);
		Assert.Equal(
			["work:stopping", $"change:{await PayloadAsync("stopping", "stopping-exec", "Created", ct).ConfigureAwait(true)}"],
			await _listener.DrainInOrderAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispose_WaitsForTheSignalsThatWait_AndSendsThem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await SettleAsync(ct).ConfigureAwait(true);
		_transport.Hold();
		await CreateAsync("disposing", ct).ConfigureAwait(true);

		ValueTask dispose = _store.DisposeAsync();
		await Task.Delay(TimeSpan.FromMilliseconds(300), ct).ConfigureAwait(true);

		Assert.False(dispose.IsCompleted);
		_transport.Release();
		await dispose.ConfigureAwait(true);
		Assert.Equal(
			["work:disposing", $"change:{await PayloadAsync("disposing", "disposing-exec", "Created", ct).ConfigureAwait(true)}"],
			await _listener.DrainInOrderAsync(ct).ConfigureAwait(true));
	}

	/// <summary>Does what the write needs, and returns the write itself and the signals it sends, sorted.</summary>
	private async Task<(Func<Task> Act, string[] Expected)> ArrangeAsync(string write, CancellationToken ct)
	{
		const string instance = "instance";
		const string execution = "instance-exec";
		switch (write)
		{
			case "create":
				return (() => CreateAsync(instance, ct), await SortedAsync(["work:" + instance, "change:" + await PayloadAsync(instance, execution, "Created", ct).ConfigureAwait(false)]).ConfigureAwait(false));
			case "checkpoint":
				{
					WorkflowClaim claim = await CreateAndClaimAsync(instance, ct).ConfigureAwait(false);
					WorkflowOutboundMessage child = Message("child", bootstrap: true);
					return (
						() => CheckpointAsync(claim, scheduleStep: false, [child], ct: ct),
						await SortedAsync(
						[
							"work:" + instance,
						"change:" + await PayloadAsync(instance, execution, "Checkpointed", ct).ConfigureAwait(false),
						"change:" + await PayloadAsync("child", "child-exec", "Created", ct).ConfigureAwait(false),
						]).ConfigureAwait(false));
				}

			case "claim-step":
				{
					await ScheduleStepAsync(instance, ct).ConfigureAwait(false);
					return (
						async () => Assert.NotNull(await Store.TryClaimStepAsync(_wait, ct).ConfigureAwait(false)),
						await SortedAsync(["change:" + await PayloadAsync(instance, execution, "StepClaimed", ct).ConfigureAwait(false)]).ConfigureAwait(false));
				}

			case "complete-step":
				{
					StepClaim step = await ScheduleAndClaimStepAsync(instance, ct).ConfigureAwait(false);
					return (
						() => Store.CompleteStepAsync(
							new StepCompletion { MessageId = step.MessageId, LockToken = step.LockToken, Response = Message(instance) },
							ct),
						await SortedAsync(["work:" + instance, "change:" + await PayloadAsync(instance, execution, "StepCompleted", ct).ConfigureAwait(false)]).ConfigureAwait(false));
				}

			case "abandon-step":
				{
					StepClaim step = await ScheduleAndClaimStepAsync(instance, ct).ConfigureAwait(false);
					return (
						() => Store.AbandonStepAsync(step.MessageId, step.LockToken, ct),
						await SortedAsync(["change:" + await PayloadAsync(instance, execution, "StepAbandoned", ct).ConfigureAwait(false)]).ConfigureAwait(false));
				}

			case "abandon-stale":
				{
					StepClaim step = await ScheduleAndClaimStepAsync(instance, ct).ConfigureAwait(false);
					return (() => Store.AbandonStepAsync(step.MessageId, Guid.NewGuid().ToString(), ct), []);
				}

			case "send":
				return (
					() => Store.SendMessagesAsync([Message("send-a"), Message("send-a"), Message("@counter@1"), Message("send-b", bootstrap: true)], ct),
					await SortedAsync(
					[
						"work:send-a",
						"entity:@counter@1",
						"work:send-b",
						"change:" + await PayloadAsync("send-b", "send-b-exec", "Created", ct).ConfigureAwait(false),
					]).ConfigureAwait(false));
			case "resolve-approval":
				{
					WorkflowClaim claim = await CreateAndClaimAsync(instance, ct).ConfigureAwait(false);
					await CheckpointAsync(claim, scheduleStep: false, approvals: OpenApproval(claim), ct: ct).ConfigureAwait(false);
					return (
						async () => Assert.Equal(WorkflowApprovalResolveResult.Accepted, await ((IWorkflowApprovalStore)_store).ResolveApprovalAsync(Resolution("approval", instance), ct).ConfigureAwait(false)),
						await SortedAsync(["work:" + instance, "change:" + await PayloadAsync(instance, execution, "ApprovalResolved", ct).ConfigureAwait(false)]).ConfigureAwait(false));
				}

			default:
				throw new ArgumentOutOfRangeException(nameof(write), write, null);
		}
	}

	private static Task<string[]> SortedAsync(string[] signals) => Task.FromResult<string[]>([.. signals.Order(StringComparer.Ordinal)]);

	private static WorkflowOutboundMessage Message(string target, bool bootstrap = false) => new()
	{
		TargetInstanceId = target,
		Payload = "message",
		TargetInstanceBootstrap = bootstrap
			? new WorkflowInstanceBootstrap { ExecutionId = $"{target}-exec", ExecutionCreatedAt = DateTime.UtcNow, Name = "Signals", Version = "1.0" }
			: null,
	};

	private static WorkflowStoreApprovalResolution Resolution(string approvalId, string instance) => new()
	{
		ApprovalId = approvalId,
		Result = new ApprovalResult(ApprovalDecision.Approve),
		DecidedBy = "tester",
		Message = Message(instance),
	};

	private static WorkflowStoreApprovalChanges OpenApproval(WorkflowClaim claim) => new()
	{
		Opened =
		[
			new WorkflowStoreApprovalOpening
			{
				Approval = new WorkflowApprovalRequest
				{
					ApprovalId = "approval",
					InstanceId = claim.InstanceId,
					ExecutionId = claim.ExecutionId,
					TaskScheduledId = 0,
					GroupName = "operations",
					Description = "Signal delivery",
					RequestedAt = claim.ExecutionCreatedAt,
					ExpiresAt = claim.ExecutionCreatedAt.AddHours(1),
				},
				TimeoutMessage = new WorkflowOutboundMessage
				{
					TargetInstanceId = claim.InstanceId,
					Payload = "timeout",
					AvailableAt = claim.ExecutionCreatedAt.AddHours(1),
				},
			},
		],
		Closed = [],
	};

	/// <summary>Sends what waits and reads what has arrived, so that what follows starts from nothing.</summary>
	private async Task SettleAsync(CancellationToken cancellationToken)
	{
		await _store.FlushSignalsAsync(cancellationToken).ConfigureAwait(false);
		_ = await _listener.DrainAsync(cancellationToken).ConfigureAwait(false);
	}

	private Task CreateAsync(string instance, CancellationToken cancellationToken) => Store.CreateWorkflowAsync(
		new CreateWorkflowRequest
		{
			InstanceId = instance,
			ExecutionId = $"{instance}-exec",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Signals",
			Version = "1.0",
			StartMessagePayload = START_PAYLOAD,
			DedupeStatuses = [],
		},
		cancellationToken);

	private async Task<WorkflowClaim> CreateAndClaimAsync(string instance, CancellationToken cancellationToken)
	{
		await CreateAsync(instance, cancellationToken).ConfigureAwait(false);
		return (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _wait, cancellationToken).ConfigureAwait(false))!;
	}

	private async Task ScheduleStepAsync(string instance, CancellationToken cancellationToken)
	{
		WorkflowClaim claim = await CreateAndClaimAsync(instance, cancellationToken).ConfigureAwait(false);
		await CheckpointAsync(claim, scheduleStep: true, ct: cancellationToken).ConfigureAwait(false);
	}

	private async Task<StepClaim> ScheduleAndClaimStepAsync(string instance, CancellationToken cancellationToken)
	{
		await ScheduleStepAsync(instance, cancellationToken).ConfigureAwait(false);
		return (await Store.TryClaimStepAsync(_wait, cancellationToken).ConfigureAwait(false))!;
	}

	private Task CheckpointAsync(WorkflowClaim claim, bool scheduleStep, IReadOnlyList<WorkflowOutboundMessage>? messages = null, WorkflowStoreApprovalChanges? approvals = null, CancellationToken ct = default)
		=> Store.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = claim.InstanceId,
				ExecutionId = claim.ExecutionId,
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(static message => message.MessageId)],
				WorkflowMessages = messages ?? [],
				TimerMessages = [],
				StepMessages = scheduleStep ? [new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = "step" }] : [],
				Approvals = approvals,
				State = new WorkflowSnapshot
				{
					Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
					Name = "Signals",
					Version = "1.0",
					Status = WorkflowStatus.Running,
					CreatedTime = claim.ExecutionCreatedAt,
					LastUpdatedTime = DateTime.UtcNow,
				},
			},
			ct);

	private async Task<string> PayloadAsync(string instanceId, string executionId, string kind, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT workflow.fn_change_payload(@instance, @execution, @kind)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("instance", instanceId);
			_ = command.Parameters.AddWithValue("execution", executionId);
			_ = command.Parameters.AddWithValue("kind", kind);
			return (string)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	private static async Task<WorkflowChange> NextAsync(IAsyncEnumerator<WorkflowChange> watch)
	{
		Assert.True(await watch.MoveNextAsync().AsTask().WaitAsync(_wait).ConfigureAwait(false));
		return watch.Current;
	}

	private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_wait);
		while (!condition())
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token).ConfigureAwait(false);
		}
	}

	/// <summary>The transport of the store under test: the real one, held on request, or failing on request.</summary>
	private sealed class TestTransport(NpgsqlDataSource dataSource) : ISignalTransport
	{
		private readonly PostgreSqlSignalTransport _inner = new(dataSource);

		private readonly Lock _gate = new();

		private readonly List<(string Channel, string Payload)[]> _sent = [];

		private TaskCompletionSource _released = Opened();

		private int _attempts;

		private bool _fails;

		/// <summary>Gets or sets whether a send that is not held throws.</summary>
		/// <value><see langword="true"/> for every send to fail.</value>
		public bool Fails
		{
			get => Volatile.Read(ref _fails);
			set => Volatile.Write(ref _fails, value);
		}

		/// <summary>Gets how many sends were started, held or not.</summary>
		/// <value>The count.</value>
		public int Attempts => Volatile.Read(ref _attempts);

		/// <summary>Gets the batches that were sent.</summary>
		/// <value>A copy of the batches, in the order they were sent.</value>
		public IReadOnlyList<(string Channel, string Payload)[]> Sent
		{
			get
			{
				lock (_gate)
				{
					return [.. _sent];
				}
			}
		}

		/// <summary>Makes every send that starts from now on wait for <see cref="Release"/>.</summary>
		public void Hold()
		{
			lock (_gate)
			{
				if (_released.Task.IsCompleted)
				{
					_released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				}
			}
		}

		/// <summary>Lets the sends that wait go on, and the later ones through.</summary>
		public void Release()
		{
			lock (_gate)
			{
				_ = _released.TrySetResult();
			}
		}

		/// <inheritdoc/>
		public async Task SendAsync(IReadOnlyList<(string Channel, string Payload)> signals, CancellationToken cancellationToken = default)
		{
			TaskCompletionSource released;
			lock (_gate)
			{
				released = _released;
			}

			_ = Interlocked.Increment(ref _attempts);
			await released.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			if (Fails)
			{
				throw new InvalidOperationException("The transport is set to fail.");
			}

			await _inner.SendAsync(signals, cancellationToken).ConfigureAwait(false);
			lock (_gate)
			{
				_sent.Add([.. signals]);
			}
		}

		private static TaskCompletionSource Opened()
		{
			TaskCompletionSource source = new(TaskCreationOptions.RunContinuationsAsynchronously);
			_ = source.TrySetResult();
			return source;
		}
	}

	/// <summary>Counts the warnings of the store.</summary>
	private sealed class RecordingLogger : ILogger<PostgreSqlWorkflowStore>
	{
		private int _warnings;

		public int Warnings => Volatile.Read(ref _warnings);

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Warning)
			{
				_ = Interlocked.Increment(ref _warnings);
			}
		}
	}

	/// <summary>Adds up what one counter of the infrastructure meter reports while it is alive.</summary>
	private sealed class MeasurementRecorder : IDisposable
	{
		private readonly MeterListener _listener = new();

		private long _total;

		public MeasurementRecorder(string instrumentName)
		{
			_listener.InstrumentPublished = (instrument, publishingListener) =>
			{
				if (ReferenceEquals(instrument.Meter, WorkflowInfrastructureMeter.Instance) && string.Equals(instrument.Name, instrumentName, StringComparison.Ordinal))
				{
					publishingListener.EnableMeasurementEvents(instrument);
				}
			};
			_listener.SetMeasurementEventCallback<long>((_, measurement, _, _) => Interlocked.Add(ref _total, measurement));
			_listener.Start();
		}

		public long Total => Interlocked.Read(ref _total);

		public void Dispose() => _listener.Dispose();
	}

	/// <summary>
	/// A raw connection that listens on the hub's change channel and on both work channels. <see cref="DrainAsync"/> sends a
	/// sentinel on the change channel and reads until it arrives: every notification committed before it has arrived by then.
	/// </summary>
	private sealed class RawListener : IAsyncDisposable
	{
		private const string SENTINEL = "sentinel";

		private readonly NpgsqlConnection _connection;

		private readonly NpgsqlDataSource _writer;

		private readonly string _changeChannel;

		private readonly Dictionary<string, string> _kinds;

		private readonly List<string> _signals = [];

		private bool _sentinelSeen;

		private RawListener(NpgsqlConnection connection, NpgsqlDataSource writer, string changeChannel, Dictionary<string, string> kinds)
		{
			_connection = connection;
			_writer = writer;
			_changeChannel = changeChannel;
			_kinds = kinds;
			_connection.Notification += OnNotification;
		}

		public static async Task<RawListener> StartAsync(PostgreSqlContainerFixture fixture, string hub, CancellationToken cancellationToken)
		{
			NpgsqlCommand names = fixture.DataSource.CreateCommand(
				"SELECT workflow.fn_change_channel(@hub), workflow.fn_notify_channel(@hub, FALSE), workflow.fn_notify_channel(@hub, TRUE)");
			Dictionary<string, string> kinds = [];
			await using (names.ConfigureAwait(false))
			{
				_ = names.Parameters.AddWithValue("hub", hub);
				NpgsqlDataReader reader = await names.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
					kinds[reader.GetString(0)] = "change";
					kinds[reader.GetString(1)] = "work";
					kinds[reader.GetString(2)] = "entity";
				}
			}

			NpgsqlConnection connection = new(fixture.ConnectionString);
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			foreach (string channel in kinds.Keys)
			{
				NpgsqlCommand listen = connection.CreateCommand();
				await using (listen.ConfigureAwait(false))
				{
					listen.CommandText = $"LISTEN \"{channel.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
					_ = await listen.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}
			}

			return new RawListener(connection, fixture.DataSource, kinds.Single(static pair => pair.Value == "change").Key, kinds);
		}

		/// <summary>Reads what arrived since the last call, as <c>kind:payload</c> sorted ordinally, up to a sentinel sent now.</summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A task that returns the signals.</returns>
		public async Task<string[]> DrainAsync(CancellationToken cancellationToken)
			=> [.. (await DrainInOrderAsync(cancellationToken).ConfigureAwait(false)).Order(StringComparer.Ordinal)];

		/// <summary>Reads what arrived since the last call, as <c>kind:payload</c> in the order of arrival, up to a sentinel sent now.</summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A task that returns the signals.</returns>
		public async Task<string[]> DrainInOrderAsync(CancellationToken cancellationToken)
		{
			NpgsqlCommand sentinel = _writer.CreateCommand("SELECT pg_notify(@channel, @payload)");
			await using (sentinel.ConfigureAwait(false))
			{
				_ = sentinel.Parameters.AddWithValue("channel", _changeChannel);
				_ = sentinel.Parameters.AddWithValue("payload", SENTINEL);
				_ = await sentinel.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}

			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(_wait);
			while (!Volatile.Read(ref _sentinelSeen))
			{
				await _connection.WaitAsync(timeout.Token).ConfigureAwait(false);
			}

			Volatile.Write(ref _sentinelSeen, false);
			string[] seen = [.. _signals];
			_signals.Clear();
			return seen;
		}

		public async ValueTask DisposeAsync()
		{
			_connection.Notification -= OnNotification;
			await _connection.DisposeAsync().ConfigureAwait(false);
		}

		private void OnNotification(object sender, NpgsqlNotificationEventArgs e)
		{
			if (e.Channel == _changeChannel && e.Payload == SENTINEL)
			{
				Volatile.Write(ref _sentinelSeen, true);
				return;
			}

			_signals.Add($"{_kinds[e.Channel]}:{e.Payload}");
		}
	}
}
