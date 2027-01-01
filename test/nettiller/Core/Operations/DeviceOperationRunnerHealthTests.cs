// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0004 // the tests open the experimental event streams

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// What the runner counts for each endpoint protocol in the health of the host.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerHealthTests
{
	private static readonly DeviceEndpointDescriptor _other = new() { Key = "other-echo", DefaultPort = 9, AcceptedSecrets = TransportSecretKinds.Token };

	/// <summary>
	/// Verifies that operations that succeed and fail count for their protocol, and not for another one.
	/// </summary>
	[Fact]
	public async Task ByProtocol_CountsTheOperationsOfEachProtocol()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		(IDeviceOperationRunner runner, NetTillerHealth health) = Build(rig);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);
		_ = await Assert.ThrowsAsync<DeviceReadException>(
			async () => await runner.RunAsync<int>(rig.NewRequest(), OperationRunnerRig.Read, static (_, _) => throw new DeviceReadException("failure-fake"), testToken));
		_ = await runner.RunAsync(rig.NewRequest() with { Descriptor = _other }, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);

		// Assert
		IReadOnlyDictionary<string, ProtocolHealth> counts = health.GetSnapshot().ByProtocol;
		Assert.Equal(["echo", "other-echo"], counts.Keys.Order(StringComparer.Ordinal));
		ProtocolHealth echo = counts["echo"];
		Assert.Equal("echo", echo.Protocol);
		Assert.Equal((2L, 1L, 0L), (echo.Operations, echo.Failures, echo.ConnectFailures));
		Assert.Equal((2L, 1L), (echo.CallsWithin, echo.FailedCallsWithin));
		Assert.NotNull(echo.LastSuccess);
		Assert.NotNull(echo.LastFailure);
		Assert.Equal((0, 0), (echo.ActiveEndpoints, echo.ActiveStreams));
		Assert.Equal((1L, 0L), (counts["other-echo"].Operations, counts["other-echo"].Failures));
		Assert.Null(counts["other-echo"].LastFailure);
	}

	/// <summary>
	/// Verifies that the failed connect step of a one-shot call, of an open and of a connection test counts as a connect failure, and each call once.
	/// </summary>
	[Fact]
	public async Task ByProtocol_CountsTheFailedConnectSteps()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		(IDeviceOperationRunner runner, NetTillerHealth health) = Build(rig);
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DeviceEndpointRequest request = rig.NewRequest() with { Connect = static (_, _) => throw new DeviceConnectionException("failure-fake") };

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await runner.RunAsync(request, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await runner.OpenEndpointAsync(request, testToken));
		_ = await runner.ProbeAsync(request, testToken);

		// Assert
		ProtocolHealth echo = health.GetSnapshot().ByProtocol["echo"];
		Assert.Equal((1L, 1L, 3L), (echo.Operations, echo.Failures, echo.ConnectFailures));
		Assert.Equal((3L, 3L), (echo.CallsWithin, echo.FailedCallsWithin));
		Assert.Null(echo.LastSuccess);
	}

	/// <summary>
	/// Verifies that an open endpoint is active until its lease is disposed, and that the open counts as a call but not as an operation.
	/// </summary>
	[Fact]
	public async Task ByProtocol_CountsTheOpenEndpoints()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		(IDeviceOperationRunner runner, NetTillerHealth health) = Build(rig);

		// Act
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), TestContext.Current.CancellationToken);
		ProtocolHealth open = health.GetSnapshot().ByProtocol["echo"];
		await lease.DisposeAsync();

		// Assert
		Assert.Equal((1, 0L, 1L), (open.ActiveEndpoints, open.Operations, open.CallsWithin));
		Assert.NotNull(open.LastSuccess);
		Assert.Equal(0, health.GetSnapshot().ByProtocol["echo"].ActiveEndpoints);
	}

	/// <summary>
	/// Verifies that the open streams of a protocol are counted until their events end, and that one which fails to start is never counted.
	/// </summary>
	[Fact]
	public async Task ByProtocol_CountsTheOpenStreams()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		(IDeviceOperationRunner runner, NetTillerHealth health) = Build(rig);
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DeviceOperationSpec subscribe = new() { Name = "echo.subscribe", Access = DeviceOperationAccess.Subscribe, Summary = "echo subscribe /a" };
		ScriptedEventSource<string> first = new();
		ScriptedEventSource<string> second = new();
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), testToken);

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadException>(
			async () => await runner.OpenStreamAsync<string>(lease, subscribe, static (_, _) => throw new DeviceReadException("failure-fake"), cancellationToken: testToken));
		int afterFailedStart = health.GetSnapshot().ByProtocol["echo"].ActiveStreams;
		DeviceEventStream<string> ending = await runner.OpenStreamAsync(lease, subscribe, (_, token) => ValueTask.FromResult(first.ReadAsync(token)), cancellationToken: testToken);
		_ = await runner.OpenStreamAsync(lease, subscribe, (_, token) => ValueTask.FromResult(second.ReadAsync(token)), cancellationToken: testToken);
		int bothOpen = health.GetSnapshot().ByProtocol["echo"].ActiveStreams;
		first.Complete();
		await ending.Completion.WaitAsync(TimeSpan.FromSeconds(30), testToken);
		int oneOpen = health.GetSnapshot().ByProtocol["echo"].ActiveStreams;
		await lease.DisposeAsync();

		// Assert
		Assert.Equal((0, 2, 1, 0), (afterFailedStart, bothOpen, oneOpen, health.GetSnapshot().ByProtocol["echo"].ActiveStreams));
	}

	/// <summary>
	/// Verifies that a canceled operation is a failed operation but says nothing about the protocol.
	/// </summary>
	[Fact]
	public async Task ByProtocol_LeavesACancellationOutOfTheWindow()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		(IDeviceOperationRunner runner, NetTillerHealth health) = Build(rig);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			async () => await runner.RunAsync<int>(
				rig.NewRequest(),
				OperationRunnerRig.Read,
				async (_, token) =>
				{
					await cancel.CancelAsync();
					token.ThrowIfCancellationRequested();
					return 0;
				},
				cancel.Token));

		// Assert
		ProtocolHealth echo = health.GetSnapshot().ByProtocol["echo"];
		Assert.Equal((1L, 1L, 0L, 0L), (echo.Operations, echo.Failures, echo.CallsWithin, echo.FailedCallsWithin));
		Assert.Null(echo.LastFailure);
	}

	/// <summary>
	/// Verifies that a host that only uses the command line has no counts by protocol.
	/// </summary>
	[Fact]
	public async Task ByProtocol_OfACommandLineCall_IsEmpty()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		ServiceProvider services = rig.Build();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act: the client has no session protocol, so the connect of its probe fails; it is counted all the same.
		_ = await Record.ExceptionAsync(() => services.GetRequiredService<INetTillerClient>().TestConnectionAsync(new DeviceTarget("dev-1") { Credentials = new DeviceCredentials("user-fake", "password-fake") }, testToken));

		// Assert
		Assert.Empty(services.GetRequiredService<NetTillerHealth>().GetSnapshot().ByProtocol);
	}

	/// <summary>
	/// Verifies that the protocols beyond the limit are counted together.
	/// </summary>
	[Fact]
	public void Counters_BeyondTheLimit_CountTogether()
	{
		// Arrange
		NetTillerProtocolCounters counters = new(TimeProvider.System);

		// Act
		for (int index = 0; index < NetTillerProtocolCounters.MAX_PROTOCOLS + 3; index++)
		{
			counters.EndpointOpened($"protocol-{index}");
		}

		// Assert
		IReadOnlyDictionary<string, ProtocolHealth> counts = counters.Snapshot(TimeSpan.FromMinutes(1));
		Assert.Equal(NetTillerProtocolCounters.MAX_PROTOCOLS + 1, counts.Count);
		Assert.Equal(3, counts["other"].ActiveEndpoints);
	}

	private static (IDeviceOperationRunner Runner, NetTillerHealth Health) Build(OperationRunnerRig rig)
	{
		ServiceProvider services = rig.Build();
		return (services.GetRequiredService<IDeviceOperationRunner>(), services.GetRequiredService<NetTillerHealth>());
	}
}
