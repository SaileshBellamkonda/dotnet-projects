// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests use the experimental endpoint test kit
#pragma warning disable GBNP0004 // the tests open the experimental event streams

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The pool group of a stream, its capacity, and what a consumer that does not keep up costs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StreamPoolTests : IAsyncDisposable
{
	private const string STREAM_GROUP = "echo-stream";

	private const int DROPPED_EVENT_ID = 9003;

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static readonly DeviceOperationSpec _subscribe = new() { Name = "echo.subscribe", Access = DeviceOperationAccess.Subscribe, Summary = "echo subscribe /a" };

	private readonly OperationRunnerRig _rig = new() { Descriptor = new() { Key = "echo", DefaultPort = 7, DefaultCapacity = 2, AcceptedSecrets = TransportSecretKinds.Token } };

	private readonly ScriptedEventSource<string> _source = new();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _rig.DisposeAsync();

	/// <summary>Verifies that a held stream leaves the operations of the other group of the device their slots.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task HeldStream_DoesNotBlockAUnaryOperationOfAnotherGroup()
	{
		IDeviceOperationRunner runner = RunnerWith(("echo", 1));
		await using DeviceEndpointLease lease = await OpenAsync(runner, STREAM_GROUP);
		await using DeviceEventStream<string> stream = await SubscribeAsync(runner, lease);

		DeviceOperationOutcome<string> outcome = await runner.RunAsync(_rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, TestContext.Current.CancellationToken);

		Assert.True(outcome.Executed);
		Assert.False(stream.Completion.IsCompleted);
	}

	/// <summary>Verifies that the capacity set for a pool group limits its leases, that the next one waits and is then refused as busy, and that the end of the first frees the slot.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task GroupOfCapacityOne_RefusesTheSecondStreamAsBusy_UntilTheFirstLeaseEnds()
	{
		IDeviceOperationRunner runner = RunnerWith(("echo", 3), (STREAM_GROUP, 1));
		DeviceEndpointLease first = await OpenAsync(runner, STREAM_GROUP);
		DeviceEventStream<string> stream = await SubscribeAsync(runner, first);

		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(() => OpenAsync(runner, STREAM_GROUP));
		Assert.Equal(NetTillerFailureKind.DeviceBusy, busy.FailureKind);

		await first.DisposeAsync();
		Assert.True(stream.Completion.IsCompletedSuccessfully);
		await using DeviceEndpointLease second = await OpenAsync(runner, STREAM_GROUP);
	}

	/// <summary>Verifies that a consumer which does not keep up ends the stream with the output limit and stops the events, by default.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task Overflow_ByDefault_FailsTheStream_AndStopsTheEvents()
	{
		await using DeviceEndpointLease lease = await OpenAsync(_rig.Runner, STREAM_GROUP);
		await using DeviceEventStream<string> stream = await SubscribeAsync(_rig.Runner, lease, new DeviceStreamOptions { Capacity = 2 });

		_source.Emit("a", "b", "c");

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken));
		await _source.Stopped.WaitAsync(_bound, TestContext.Current.CancellationToken);
		Assert.Empty(DroppedLines());
	}

	/// <summary>Verifies that a stream which drops the oldest events counts them and says so once, without their content.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task Overflow_WithDropOldest_CountsTheDropped_AndLogsOneLine()
	{
		await using DeviceEndpointLease lease = await OpenAsync(_rig.Runner, STREAM_GROUP);
		await using DeviceEventStream<string> stream = await SubscribeAsync(_rig.Runner, lease, new DeviceStreamOptions { Capacity = 2, OverflowPolicy = DeviceStreamOverflowPolicy.DropOldest });

		_source.Emit("secret-1", "secret-2", "secret-3", "secret-4", "secret-5");
		_source.Complete();
		await stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken);

		Assert.Equal(3, stream.DroppedCount);
		RecordedLogEntry line = Assert.Single(DroppedLines());
		Assert.Equal(LogLevel.Debug, line.Level);
		Assert.Equal("A stream dropped events because they were not read fast enough. Operation=echo.subscribe, DeviceType=linux, DroppedCount=3.", line.Text);
	}

	/// <summary>Verifies that a stream which drops nothing says nothing about it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task StreamThatDropsNothing_LogsNoLine()
	{
		await using DeviceEndpointLease lease = await OpenAsync(_rig.Runner, STREAM_GROUP);
		await using DeviceEventStream<string> stream = await SubscribeAsync(_rig.Runner, lease, new DeviceStreamOptions { OverflowPolicy = DeviceStreamOverflowPolicy.DropOldest });

		_source.Emit("a");
		_source.Complete();
		await stream.Completion.WaitAsync(_bound, TestContext.Current.CancellationToken);

		Assert.Empty(DroppedLines());
	}

	private IDeviceOperationRunner RunnerWith(params (string Name, int Capacity)[] capacities) =>
		_rig.Build(services => services.Configure<EndpointPoolOptions>(pools =>
		{
			foreach ((string name, int capacity) in capacities)
			{
				pools.Capacity[name] = capacity;
			}
		})).GetRequiredService<IDeviceOperationRunner>();

	private async Task<DeviceEndpointLease> OpenAsync(IDeviceOperationRunner runner, string group) =>
		await runner.OpenEndpointAsync(_rig.NewRequest() with { PoolGroup = group }, TestContext.Current.CancellationToken);

	private async Task<DeviceEventStream<string>> SubscribeAsync(IDeviceOperationRunner runner, DeviceEndpointLease lease, DeviceStreamOptions? options = null) =>
		await runner.OpenStreamAsync(
			lease, _subscribe, (_, token) => ValueTask.FromResult(_source.ReadAsync(token)), options, TestContext.Current.CancellationToken);

	private List<RecordedLogEntry> DroppedLines() => [.. _rig.Sinks.LogEntries.Where(static entry => entry.EventId == DROPPED_EVENT_ID)];
}
