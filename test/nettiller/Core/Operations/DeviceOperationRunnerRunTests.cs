// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation runner

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The operation of the runner on a lease: the order of the pipeline, and what becomes of a failure of the work, of a lost lease and of a cancellation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerRunTests
{
	private const string SECRET = "token-fake";

	/// <summary>
	/// Verifies that the start of an operation is audited before the approval hook is asked, and the work runs after both.
	/// </summary>
	[Fact]
	public async Task RunAsync_AuditsTheStart_ThenAsksForApproval_ThenRunsTheWork()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		EventLog events = new();
		IDeviceOperationRunner runner = rig.Build(
			services => services.AddSingleton<IAuditSink>(new LoggingSink(events)).AddSingleton<IApprovalHook>(new LoggingHook(events)),
			static options => options.AuditFailureMode = AuditFailureMode.FailClosed,
			approvalHook: false).GetRequiredService<IDeviceOperationRunner>();

		// Act
		_ = await runner.RunAsync(
			rig.NewRequest(),
			OperationRunnerRig.Write,
			(_, _) =>
			{
				events.Add("work");
				return ValueTask.FromResult(0);
			},
			TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["audit:Started", "approval", "work", "audit:Succeeded"], events.Snapshot);
	}

	/// <summary>
	/// Verifies that a failure that is not a NetTiller failure, after a write was sent, is reported with an unknown state of the device and keeps the failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheWorkFailsAfterAWrite_WrapsAForeignFailure()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IOException thrown = new("failure-fake");

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(() => FailAsync(rig, thrown, writeSent: true));

		// Assert
		Assert.Equal(DeviceOperationRunner.WRITE_FAILED_MESSAGE, failure.Message);
		Assert.Same(thrown, failure.InnerException);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.False(failure.IsRetriable);
	}

	/// <summary>
	/// Verifies that the failure classifiers give a foreign failure after a write its kind.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAClassifiedFailureFollowsAWrite_TakesTheKindOfTheClassifier()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = rig.Build(static services => services.AddSingleton<IFailureClassifier>(new ReadClassifier())).GetRequiredService<IDeviceOperationRunner>();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(
			async () => await runner.RunAsync<int>(
				rig.NewRequest(),
				OperationRunnerRig.Write,
				static (scope, _) =>
				{
					scope.NoteWriteSent();
					throw new IOException("failure-fake");
				},
				TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadFailed, failure.FailureKind);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a NetTiller failure after a write is the same exception, with an unknown state of the device unless it states an impact itself.
	/// </summary>
	/// <param name="stated">The impact that the exception states, or <see langword="null"/>.</param>
	/// <param name="expected">The impact that the caller sees.</param>
	[Theory]
	[InlineData(null, DeviceStateImpact.Unknown)]
	[InlineData(DeviceStateImpact.None, DeviceStateImpact.None)]
	[InlineData(DeviceStateImpact.Changed, DeviceStateImpact.Changed)]
	public async Task RunAsync_WhenTheWorkFailsAfterAWrite_KeepsANetTillerFailure(DeviceStateImpact? stated, DeviceStateImpact expected)
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		DeviceConnectionException thrown = stated is { } impact ? new DeviceConnectionException("failure-fake") { DeviceStateImpact = impact } : new DeviceConnectionException("failure-fake");

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => FailAsync(rig, thrown, writeSent: true));

		// Assert
		Assert.Same(thrown, failure);
		Assert.Equal(expected, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a failure before any write reaches the caller as it is.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheWorkFailsBeforeAWrite_ThrowsTheFailureItself()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IOException thrown = new("failure-fake");

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(() => FailAsync(rig, thrown, writeSent: false));

		// Assert
		Assert.Same(thrown, failure);
	}

	/// <summary>
	/// Verifies that the text of a failure of the work, which may quote a secret, reaches no log, audit event or span.
	/// </summary>
	/// <param name="writeSent">Whether a write was sent before the failure.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RunAsync_WhenTheWorkFails_NeverPassesOnTheTextOfTheFailure(bool writeSent)
	{
		// Arrange
		await using OperationRunnerRig rig = new();

		// Act
		_ = await Record.ExceptionAsync(() => FailAsync(rig, new IOException($"the device printed {SECRET}"), writeSent));

		// Assert
		Assert.NotEmpty(rig.Sinks.AuditEvents);
		Assert.DoesNotContain(rig.Sinks.LogEntries, static entry => entry.Text.Contains(SECRET, StringComparison.Ordinal));
		Assert.DoesNotContain(rig.Sinks.AuditEvents, static audit => audit.ToString().Contains(SECRET, StringComparison.Ordinal));
		Assert.DoesNotContain(rig.Sinks.Activities.SelectMany(static activity => activity.Tags.Values), static value => value?.ToString()?.Contains(SECRET, StringComparison.Ordinal) == true);
	}

	/// <summary>
	/// Verifies that a lease that is lost during the work ends the operation with the loss, as a command-line lease reports it, and cancels the token of the work; after a write the failure is never retriable.
	/// </summary>
	/// <param name="writeSent">Whether a write was sent before the loss.</param>
	/// <param name="retriable">Whether the caller may repeat the operation.</param>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public async Task RunAsync_WhenTheLeaseIsLost_FailsWithTheLoss(bool writeSent, bool retriable)
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		await using DeviceEndpointLease lease = await rig.Runner.OpenEndpointAsync(rig.NewRequest(), testToken);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task running = rig.Runner.RunAsync<int>(
			lease,
			OperationRunnerRig.Read,
			async (scope, token) =>
			{
				if (writeSent)
				{
					scope.NoteWriteSent();
				}

				started.SetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, token);
				return 0;
			},
			testToken).AsTask();
		await started.Task.WaitAsync(testToken);

		// Act
		await rig.Leases.LoseAllAsync();
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => running);

		// Assert
		Assert.Equal(DeviceSessionLease.LOST_MESSAGE, failure.Message);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.Equal(retriable, failure.IsRetriable);
	}

	/// <summary>
	/// Verifies that an operation on a lease that is already lost runs no work.
	/// </summary>
	[Fact]
	public async Task RunAsync_OnALostLease_RunsNoWork()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		await using DeviceEndpointLease lease = await rig.Runner.OpenEndpointAsync(rig.NewRequest(), testToken);
		await rig.Leases.LoseAllAsync();
		int ran = 0;

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(
			async () => await rig.Runner.RunAsync(lease, OperationRunnerRig.Read, (_, _) => ValueTask.FromResult(Interlocked.Increment(ref ran)), testToken));

		// Assert
		Assert.Equal(DeviceSessionLease.LOST_MESSAGE, failure.Message);
		Assert.Equal(0, ran);
	}

	/// <summary>
	/// Verifies that a cancellation by the caller stays a cancellation, after a write too.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheCallerCancelsAfterAWrite_ThrowsTheCancellation()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		// Act
		Task running = rig.Runner.RunAsync<int>(
			rig.NewRequest(),
			OperationRunnerRig.Write,
			async (scope, token) =>
			{
				scope.NoteWriteSent();
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return 0;
			},
			cancel.Token).AsTask();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
	}

	/// <summary>
	/// Verifies that a connection whose operation failed is not pooled, and that one whose operation succeeded is.
	/// </summary>
	/// <param name="fails">Whether the operation fails.</param>
	/// <param name="connections">The connections that two operations open.</param>
	[Theory]
	[InlineData(false, 1)]
	[InlineData(true, 2)]
	public async Task RunAsync_PoolsAConnectionOnlyAfterSuccess(bool fails, int connections)
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DeviceEndpointRequest request = rig.NewRequest() with { Reuse = true };

		// Act
		_ = await Record.ExceptionAsync(
			async () => await rig.Runner.RunAsync<int>(request, OperationRunnerRig.Read, (_, _) => fails ? throw new IOException("failure-fake") : ValueTask.FromResult(0), testToken));
		_ = await rig.Runner.RunAsync(request, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);

		// Assert
		Assert.Equal(connections, rig.Device.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that an operation counts once in the health of the host, as a command and, for a one-shot call, as a connect attempt.
	/// </summary>
	[Fact]
	public async Task RunAsync_CountsOnceInTheHealthOfTheHost()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		ServiceProvider services = rig.Build();
		IDeviceOperationRunner runner = services.GetRequiredService<IDeviceOperationRunner>();

		// Act
		_ = await Record.ExceptionAsync(
			async () => await runner.RunAsync<int>(rig.NewRequest(), OperationRunnerRig.Read, static (_, _) => throw new DeviceReadException("failure-fake"), TestContext.Current.CancellationToken));

		// Assert
		NetTillerHealthSnapshot health = services.GetRequiredService<NetTillerHealth>().GetSnapshot();
		Assert.Equal(1, health.ConnectAttempts);
		Assert.Equal(0, health.ConnectFailures);
		Assert.Equal(1, health.CommandRuns);
		Assert.Equal(1, health.CommandFailures);
	}

	/// <summary>
	/// Verifies that an operation on an open lease names the actor of the request that opened it, and that a disposed lease takes no operation.
	/// </summary>
	[Fact]
	public async Task RunAsync_OnALease_UsesTheActorOfItsRequest_UntilItIsDisposed()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DeviceEndpointRequest request = rig.NewRequest();
		DeviceEndpointLease lease = await rig.Runner.OpenEndpointAsync(request with { Target = request.Target with { Actor = new OperationActor("opener-fake") } }, testToken);

		// Act
		_ = await rig.Runner.RunAsync(lease, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);
		await lease.DisposeAsync();
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await rig.Runner.RunAsync(lease, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken));

		// Assert
		Assert.All(rig.Sinks.AuditEvents, static audit => Assert.Equal("opener-fake", audit.Actor));
	}

	private static Task<DeviceOperationOutcome<int>> FailAsync(OperationRunnerRig rig, Exception thrown, bool writeSent) =>
		rig.Runner.RunAsync<int>(
			rig.NewRequest(),
			OperationRunnerRig.Write,
			(scope, _) =>
			{
				if (writeSent)
				{
					scope.NoteWriteSent();
				}

				throw thrown;
			},
			TestContext.Current.CancellationToken).AsTask();

	private sealed class ReadClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) =>
			exception is IOException ? new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: true, DeviceStateImpact.None) : null;
	}

	private sealed class EventLog
	{
		private readonly Lock _gate = new();

		private readonly List<string> _events = [];

		public IReadOnlyList<string> Snapshot
		{
			get
			{
				lock (_gate)
				{
					return [.. _events];
				}
			}
		}

		public void Add(string name)
		{
			lock (_gate)
			{
				_events.Add(name);
			}
		}
	}

	private sealed class LoggingSink(EventLog events) : IAuditSink
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
		{
			events.Add($"audit:{auditEvent.Outcome}");
			return ValueTask.CompletedTask;
		}
	}

	private sealed class LoggingHook(EventLog events) : IApprovalHook
	{
		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
		{
			events.Add("approval");
			return ValueTask.FromResult(ApprovalDecision.Approve([]));
		}
	}
}
