// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests use the experimental endpoint test kit
#pragma warning disable GBNP0004 // the tests open the experimental event streams

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The long-lived operations of the runner beyond the contract scenarios: what it refuses, how the one pass through the pipeline spans the stream, and how the lease ends its streams.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerStreamTests : IAsyncDisposable
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static readonly DeviceOperationSpec _subscribe = new() { Name = "echo.subscribe", Access = DeviceOperationAccess.Subscribe, Summary = "echo subscribe /a" };

	private readonly OperationRunnerRig _rig = new();

	private readonly ScriptedEventSource<string> _source = new();

	private int _opens;

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _rig.DisposeAsync();

	/// <summary>Verifies that a spec which is no subscription, writes or is a dry run opens nothing.</summary>
	/// <param name="access">The access of the spec.</param>
	/// <param name="dryRun">Whether it is a dry run.</param>
	/// <param name="writes">Whether it states a write.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData(DeviceOperationAccess.Read, false, false)]
	[InlineData(DeviceOperationAccess.Subscribe, true, false)]
	[InlineData(DeviceOperationAccess.Subscribe, false, true)]
	public async Task SpecThatIsNoStream_IsRefused_BeforeAnything(DeviceOperationAccess access, bool dryRun, bool writes)
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);
		DeviceOperationSpec spec = _subscribe with { Access = access, DryRun = dryRun, Writes = writes ? [new() { Kind = WriteKind.Operation, Text = "echo set /a" }] : [] };

		ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(() => OpenAsync(_rig.Runner, lease, spec));

		Assert.Equal("spec", refused.ParamName);
		Assert.Equal(0, _opens);
		Assert.Empty(Records());
	}

	/// <summary>Verifies that a canceled token stops the call before anything is asked.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task CanceledToken_OpensNothing()
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OpenAsync(_rig.Runner, lease, _subscribe, cancellationToken: new CancellationToken(canceled: true)));

		Assert.Equal(0, _opens);
		Assert.Empty(Records());
	}

	/// <summary>Verifies that a failure to start reaches the caller of the open as itself and is audited once.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FailureToStart_ReachesTheCaller_AndIsAudited()
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);
		DeviceReadException fault = new("failure-fake");

		DeviceReadException thrown = await Assert.ThrowsAsync<DeviceReadException>(
			() => _rig.Runner.OpenStreamAsync<string>(lease, _subscribe, (_, _) => throw fault, cancellationToken: TestContext.Current.CancellationToken).AsTask());

		Assert.Same(fault, thrown);
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Failed], Outcomes());
	}

	/// <summary>Verifies that a start which answers no events is a failure to start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task StartWithoutEvents_Fails()
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);

		_ = await Assert.ThrowsAsync<InvalidOperationException>(
			() => _rig.Runner.OpenStreamAsync<string>(lease, _subscribe, static (_, _) => default, cancellationToken: TestContext.Current.CancellationToken).AsTask());

		Assert.Equal([AuditOutcome.Started, AuditOutcome.Failed], Outcomes());
	}

	/// <summary>Verifies that a failure of the events ends the stream with that failure and one failed end record.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FailureOfTheEvents_EndsTheStreamWithIt()
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);
		await using DeviceEventStream<string> stream = await OpenAsync(_rig.Runner, lease, _subscribe);
		DeviceReadException fault = new("failure-fake");

		_source.Fail(fault);

		Assert.Same(fault, await Assert.ThrowsAsync<DeviceReadException>(() => stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken)));
		AuditEvent end = Records()[^1];
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Failed], Outcomes());
		Assert.Equal(fault.FailureKind, end.FailureKind);
		Assert.Equal(DeviceOperationAccess.Subscribe, end.Access);
	}

	/// <summary>Verifies that the filters run once and span the stream, and see how it ended.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task Filters_RunOnce_AndSpanTheStream()
	{
		ObservingFilter filter = new();
		IDeviceOperationRunner runner = RunnerWith(filter);
		await using DeviceEndpointLease lease = await OpenLeaseAsync(runner);

		await using DeviceEventStream<string> stream = await OpenAsync(runner, lease, _subscribe);

		Assert.Equal(1, filter.Entered);
		Assert.False(filter.Left.IsCompleted);
		Assert.DoesNotContain(_rig.Sinks.Activities, IsSpanOfTheSubscription);

		_source.Complete();
		await stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken);

		Assert.Null(await filter.Left.WaitAsync(_bound, TestContext.Current.CancellationToken));
		Assert.Equal(1, filter.Entered);
		_ = Assert.Single(_rig.Sinks.Activities, IsSpanOfTheSubscription);
	}

	/// <summary>Verifies that a filter which ends the operation without running it refuses the open.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FilterThatRunsNothing_RefusesTheOpen()
	{
		IDeviceOperationRunner runner = RunnerWith(new SkippingFilter());
		await using DeviceEndpointLease lease = await OpenLeaseAsync(runner);

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(runner, lease, _subscribe));

		Assert.Equal(0, _opens);
	}

	/// <summary>Verifies that the events do not go on past a filter that leaves before they end.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FilterThatLeavesEarly_EndsTheStream()
	{
		LeavingFilter filter = new();
		IDeviceOperationRunner runner = RunnerWith(filter);
		await using DeviceEndpointLease lease = await OpenLeaseAsync(runner);
		await using DeviceEventStream<string> stream = await OpenAsync(runner, lease, _subscribe);

		filter.Leave();

		await _source.Stopped.WaitAsync(_bound, TestContext.Current.CancellationToken);
		_ = await Task.WhenAny(stream.Completion).WaitAsync(_bound, TestContext.Current.CancellationToken);
	}

	/// <summary>Verifies that a filter which leaves while the stream is still starting refuses the open, and that the events asked for do not go on.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FilterThatLeavesWhileTheStreamStarts_RefusesTheOpen_AndStopsTheEvents()
	{
		LeavingFilter filter = new();
		IDeviceOperationRunner runner = RunnerWith(filter);
		await using DeviceEndpointLease lease = await OpenLeaseAsync(runner);
		TaskCompletionSource start = new(TaskCreationOptions.RunContinuationsAsynchronously);
		filter.Leave();

		_ = await Assert.ThrowsAsync<InvalidOperationException>(
			() => runner.OpenStreamAsync(
				lease,
				_subscribe,
				async (_, token) =>
				{
					await start.Task;
					return _source.ReadAsync(token);
				},
				cancellationToken: TestContext.Current.CancellationToken).AsTask().WaitAsync(_bound, TestContext.Current.CancellationToken));

		start.SetResult();

		await _source.Stopped.WaitAsync(_bound, TestContext.Current.CancellationToken);
	}

	/// <summary>Verifies that a fail-closed audit writes the start once, and that a refused start record starts nothing.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FailClosedAudit_WritesTheStartOnce_AndRefusesAnUnrecordedOne()
	{
		IDeviceOperationRunner runner = _rig.Build(configure: static options => options.AuditFailureMode = AuditFailureMode.FailClosed).GetRequiredService<IDeviceOperationRunner>();
		await using DeviceEndpointLease lease = await OpenLeaseAsync(runner);

		await using (DeviceEventStream<string> stream = await OpenAsync(runner, lease, _subscribe))
		{
			Assert.Equal([AuditOutcome.Started], Outcomes());
		}

		_rig.Sinks.AuditFails = true;
		_ = await Assert.ThrowsAsync<NetTillerException>(() => OpenAsync(runner, lease, _subscribe));

		Assert.Equal(1, _opens);
	}

	/// <summary>Verifies that an audit which does not fail closed records no start of a unary operation, and opens a stream whose records it cannot write.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task FailOpenAudit_RecordsNoStartOfAUnaryOperation_AndDoesNotRefuseAStream()
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);

		_ = await _rig.Runner.RunAsync(lease, _subscribe, OperationRunnerRig.ReadWork, TestContext.Current.CancellationToken);
		Assert.Equal([AuditOutcome.Succeeded], Outcomes());

		_rig.Sinks.AuditFails = true;
		await using DeviceEventStream<string> stream = await OpenAsync(_rig.Runner, lease, _subscribe);

		Assert.Equal(1, _opens);
	}

	/// <summary>Verifies that the disposal of a lease ends every stream of it before it returns.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task LeaseDisposal_EndsEveryStreamOfTheLease()
	{
		DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);
		ScriptedEventSource<string> second = new();
		DeviceEventStream<string> one = await OpenAsync(_rig.Runner, lease, _subscribe);
		DeviceEventStream<string> two = await _rig.Runner.OpenStreamAsync(
			lease, _subscribe, (_, token) => ValueTask.FromResult(second.ReadAsync(token)), cancellationToken: TestContext.Current.CancellationToken);

		await lease.DisposeAsync().AsTask().WaitAsync(_bound, TestContext.Current.CancellationToken);

		Assert.True(one.Completion.IsCompletedSuccessfully);
		Assert.True(two.Completion.IsCompletedSuccessfully);
		Assert.True(_source.Stopped.IsCompleted);
		Assert.True(second.Stopped.IsCompleted);
		Assert.Equal(2, Outcomes().Count(static outcome => outcome == AuditOutcome.Succeeded));
	}

	/// <summary>Verifies that a disposed lease opens no stream.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task DisposedLease_OpensNoStream()
	{
		DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);
		await lease.DisposeAsync();

		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => OpenAsync(_rig.Runner, lease, _subscribe));

		Assert.Equal(0, _opens);
	}

	/// <summary>Verifies that a lease which is disposed while its stream starts ends that stream and refuses the open.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task LeaseDisposedWhileTheStreamStarts_EndsTheStream()
	{
		DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);

		_ = await Assert.ThrowsAsync<ObjectDisposedException>(
			() => _rig.Runner.OpenStreamAsync(
				lease,
				_subscribe,
				async (_, token) =>
				{
					await lease.DisposeAsync();
					return _source.ReadAsync(token);
				},
				cancellationToken: TestContext.Current.CancellationToken).AsTask().WaitAsync(_bound, TestContext.Current.CancellationToken));

		await _source.Stopped.WaitAsync(_bound, TestContext.Current.CancellationToken);
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], Outcomes());
	}

	/// <summary>Verifies that the counts of open streams, of the instrument and of the health snapshot, return to zero whatever ends the stream.</summary>
	/// <param name="ending">What ends the stream.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("source end")]
	[InlineData("source failure")]
	[InlineData("overflow")]
	[InlineData("lost lease")]
	[InlineData("stream disposal")]
	[InlineData("lease disposal")]
	[InlineData("canceled token")]
	public async Task OpenStreams_AreCountedUntilTheyEnd(string ending)
	{
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		ServiceProvider services = _rig.Build();
		IDeviceOperationRunner runner = services.GetRequiredService<IDeviceOperationRunner>();
		NetTillerHealth health = services.GetRequiredService<NetTillerHealth>();
		await using DeviceEndpointLease lease = await OpenLeaseAsync(runner);
		await using DeviceEventStream<string> stream = await runner.OpenStreamAsync(
			lease, _subscribe, (_, token) => ValueTask.FromResult(_source.ReadAsync(token)), new DeviceStreamOptions { Capacity = 1 }, caller.Token);
		Assert.Equal([1d], Measured(NetTillerTelemetryNames.METRIC_STREAM_ACTIVE));
		Assert.Equal(1, health.GetSnapshot().ByProtocol["echo"].ActiveStreams);

		switch (ending)
		{
			case "source end":
				_source.Complete();
				break;
			case "source failure":
				_source.Fail(new DeviceReadException("failure-fake"));
				break;
			case "overflow":
				_source.Emit("a", "b");
				break;
			case "lost lease":
				await _rig.Leases.LoseAllAsync();
				break;
			case "stream disposal":
				await stream.DisposeAsync();
				break;
			case "lease disposal":
				await lease.DisposeAsync();
				break;
			default:
				await caller.CancelAsync();
				break;
		}

		_ = await Task.WhenAny(stream.Completion).WaitAsync(_bound, TestContext.Current.CancellationToken);

		Assert.Equal([1d, -1d], Measured(NetTillerTelemetryNames.METRIC_STREAM_ACTIVE));
		Assert.Equal(0, health.GetSnapshot().ByProtocol["echo"].ActiveStreams);
	}

	/// <summary>Verifies that the events counted are those the consumer got, and neither those that were dropped nor those left in the buffer.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task CountedEvents_AreTheDeliveredOnes()
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);
		await using DeviceEventStream<string> stream = await _rig.Runner.OpenStreamAsync(
			lease,
			_subscribe,
			(_, token) => ValueTask.FromResult(_source.ReadAsync(token)),
			new DeviceStreamOptions { Capacity = 3, OverflowPolicy = DeviceStreamOverflowPolicy.DropOldest },
			TestContext.Current.CancellationToken);
		_source.Emit("a", "b", "c", "d", "e");
		_source.Complete();
		await stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken);
		Assert.Empty(Measured(NetTillerTelemetryNames.METRIC_STREAM_EVENTS));

		int read = 0;
		await foreach (string item in stream.ReadAllAsync(TestContext.Current.CancellationToken))
		{
			if (++read == 2)
			{
				break;
			}
		}

		Assert.Equal([1d, 1d], Measured(NetTillerTelemetryNames.METRIC_STREAM_EVENTS));
		RecordedMeasurement counted = _rig.Sinks.Measurements.First(static measurement => measurement.Instrument == NetTillerTelemetryNames.METRIC_STREAM_EVENTS);
		Assert.Equal("linux", counted.Tags[NetTillerTelemetryNames.TAG_DEVICE_TYPE]);
		Assert.Equal("echo", counted.Tags[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME]);
	}

	/// <summary>Verifies that a stream that never started is not counted.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task StreamThatFailsToStart_IsNotCounted()
	{
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);

		_ = await Assert.ThrowsAsync<DeviceReadException>(
			() => _rig.Runner.OpenStreamAsync<string>(lease, _subscribe, static (_, _) => throw new DeviceReadException("failure-fake"), cancellationToken: TestContext.Current.CancellationToken).AsTask());

		Assert.Empty(Measured(NetTillerTelemetryNames.METRIC_STREAM_ACTIVE));
	}

	/// <summary>Verifies that a protocol which guards every operation tells its guard how the stream ended, at its end.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task GuardedProtocol_TellsTheGuardAtTheEndOfTheStream()
	{
		_rig.Descriptor = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, GuardEveryOperation = true };
		await using DeviceEndpointLease lease = await OpenLeaseAsync(_rig.Runner);
		int outcomes = _rig.Sinks.GuardOutcomes.Count;
		await using DeviceEventStream<string> stream = await OpenAsync(_rig.Runner, lease, _subscribe);
		Assert.Equal(outcomes, _rig.Sinks.GuardOutcomes.Count);

		_source.Complete();
		await stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken);

		Assert.Equal(outcomes + 1, _rig.Sinks.GuardOutcomes.Count);
	}

	private static bool IsSpanOfTheSubscription(RecordedActivity activity) =>
		activity.Tags.TryGetValue(NetTillerTelemetryNames.ATTRIBUTE_OPERATION_NAME, out object? name) && _subscribe.Name.Equals(name);

	private async Task<DeviceEndpointLease> OpenLeaseAsync(IDeviceOperationRunner runner) =>
		await runner.OpenEndpointAsync(_rig.NewRequest(), TestContext.Current.CancellationToken);

	private Task<DeviceEventStream<string>> OpenAsync(IDeviceOperationRunner runner, DeviceEndpointLease lease, DeviceOperationSpec spec, CancellationToken? cancellationToken = null) =>
		runner.OpenStreamAsync(
			lease,
			spec,
			(scope, token) =>
			{
				_ = Interlocked.Increment(ref _opens);
				return ValueTask.FromResult(_source.ReadAsync(token));
			},
			cancellationToken: cancellationToken ?? TestContext.Current.CancellationToken).AsTask();

	private IDeviceOperationRunner RunnerWith(INetTillerOperationFilter filter) =>
		_rig.Build(services => services.AddSingleton(filter)).GetRequiredService<IDeviceOperationRunner>();

	// The open of the lease is an audited operation of its own, so only the events of the subscription count.
	private List<AuditEvent> Records() => [.. _rig.Sinks.AuditEvents.Where(static auditEvent => auditEvent.OperationName == _subscribe.Name)];

	private List<double> Measured(string instrument) => [.. _rig.Sinks.Measurements.Where(measurement => measurement.Instrument == instrument).Select(static measurement => measurement.Value)];

	private List<AuditOutcome> Outcomes() => [.. Records().Select(static auditEvent => auditEvent.Outcome)];

	private sealed class ObservingFilter : INetTillerOperationFilter
	{
		private readonly TaskCompletionSource<Exception?> _left = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _entered;

		internal int Entered => Volatile.Read(ref _entered);

		internal Task<Exception?> Left => _left.Task;

		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			if (context.OperationName != _subscribe.Name)
			{
				return await continuation(cancellationToken);
			}

			_ = Interlocked.Increment(ref _entered);
			T result = await continuation(cancellationToken);
			_ = _left.TrySetResult(null);
			return result;
		}
	}

	// Returns when the test says so, and leaves what it runs behind.
	private sealed class LeavingFilter : INetTillerOperationFilter
	{
		private readonly TaskCompletionSource _leave = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal void Leave() => _leave.SetResult();

		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			if (context.OperationName != _subscribe.Name)
			{
				return await continuation(cancellationToken);
			}

			Task running = continuation(cancellationToken).AsTask();
			_ = await Task.WhenAny(running, _leave.Task);
			return default!;
		}
	}

	private sealed class SkippingFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) =>
			context.OperationName == _subscribe.Name ? default : continuation(cancellationToken);
	}
}
