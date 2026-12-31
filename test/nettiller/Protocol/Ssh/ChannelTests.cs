// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The channel provider against the in-process server.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ChannelTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Capabilities_AreReported()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		ChannelScenarios.CapabilitiesAreReported(transport.Channels, SshOptions.DEFAULT_MAX_CONCURRENT_CHANNELS);
	}

	[Fact]
	public async Task Provider_IsTheSameInstance_ForTheLifeOfTheTransport()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		Assert.Same(transport.Channels, transport.Channels);
	}

	[Fact]
	public async Task CapabilityProvider_OffersTheProviderOfThisConnection_AndNothingForOtherTransports()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		SshChannelCapabilityProvider capability = new();
		FakeCapabilityContext ours = new(transport);
		await using ForeignTransport foreignTransport = new();
		FakeCapabilityContext foreign = new(foreignTransport);

		ISshChannelProvider? provided = await capability.TryProvideAsync(ours, Ct);
		ISshChannelProvider? none = await capability.TryProvideAsync(foreign, Ct);

		Assert.Same(transport.Channels, provided);
		Assert.Null(none);
	}

	[Fact]
	public async Task Exec_ReturnsOutputAndExitStatus()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.ExecReturnsOutputAndStatusAsync(transport.Channels, "echo hello there", "hello there\n", 0, Ct);
		await ChannelScenarios.ExecReturnsOutputAndStatusAsync(transport.Channels, "exit 7", string.Empty, 7, Ct);
		Assert.Equal(["echo hello there", "exit 7"], server.ExecRequests);
	}

	[Fact]
	public async Task Exec_StandardInput_ReachesTheCommand_AndCompleteWritingEndsIt()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.ExecStandardInputEndsWithCompleteWritingAsync(transport.Channels, "cat", Ct);
	}

	[Fact]
	public async Task DirectTcpIp_CarriesBytesBothWays_AndEndsOnCompleteWriting()
	{
		using LoopbackTarget target = new(echo: true);
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.DirectTcpIpCarriesBytesBothWaysAsync(transport.Channels, CarrierServer.HOST, target.Port, Ct);

		Assert.Equal([$"{CarrierServer.HOST}:{target.Port}"], server.ForwardRequests);
		Assert.Equal(1, target.Accepted);
	}

	[Fact]
	public async Task DirectTcpIp_ToATargetTheDeviceRefuses_EndsTheStream()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.DirectTcpIpToARefusedTargetEndsTheStreamAsync(transport.Channels, CarrierServer.HOST, 9, Ct);
	}

	[Fact]
	public async Task Budget_RefusesAtOnce_AndAClosedChannelGivesItsSlotBack()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct, static options => options.MaxConcurrentChannels = 3);

		await ChannelScenarios.BudgetRefusesAtOnceAndSlotsComeBackAsync(transport, "hold", Ct);

		Assert.Equal(3, server.ExecRequests.Count);
	}

	[Fact]
	public async Task OutputNobodyReads_ClosesOnlyThatChannel_AtItsLimit()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.OverflowClosesOnlyTheChannelAsync(transport, "flood 20000000", 64 * 1024, Ct);
	}

	[Fact]
	public async Task DisposeOfARunningChannel_IsBounded_AndEndsItsStreams()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.DisposeOfARunningChannelIsBoundedAsync(transport, "hold", Ct);
	}

	[Fact]
	public async Task CancelledRead_ReturnsWithinOneSecond()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.CancelledReadReturnsPromptlyAsync(transport.Channels, "hold", Ct);
	}

	[Fact]
	public async Task OpenAfterClose_IsAConnectionFailure()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.OpenAfterCloseIsAConnectionFailureAsync(transport, Ct);
	}

	[Fact]
	public async Task ConcurrentOpens_AreIndependent()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct, static options => options.MaxConcurrentChannels = 8);

		await ChannelScenarios.ConcurrentOpensAreIndependentAsync(transport.Channels, 6, Ct);
	}

	[Fact]
	public async Task InvalidArguments_AreRejected_BeforeTheBudgetIsTouched()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		await ChannelScenarios.InvalidArgumentsAreRejectedBeforeTheBudgetAsync(transport, Ct);
	}

	[Fact]
	public async Task TransportDispose_WithOpenChannels_IsBounded_AndLeavesNoAbandonedClose()
	{
		using LoopbackTarget target = new(echo: true);
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, cancellationToken: Ct);
		int abandoned = 0;
		IDeviceTransport created = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(
			SshHarness.Request(server, onAbandoned: _ => Interlocked.Increment(ref abandoned), closeTimeout: TimeSpan.FromSeconds(5)),
			Ct);
		SshShellTransport transport = (SshShellTransport)created;
		ISshChannel exec = await transport.Channels.OpenExecAsync("hold", cancellationToken: Ct);
		ISshChannel forward = await transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, target.Port, cancellationToken: Ct);
		await forward.Stream.WriteAsync((byte[])[1, 2, 3], Ct);
		_ = await StreamReading.ReadExactlyAsync(forward.Stream, 3, TimeSpan.FromSeconds(10), Ct);
		Stopwatch watch = Stopwatch.StartNew();

		await transport.DisposeAsync();
		watch.Stop();

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"The dispose with two open channels took {watch.Elapsed.TotalSeconds:0.0} s.");
		Assert.Equal(0, Volatile.Read(ref abandoned));
		Assert.True(await server.WaitForNoSessionsAsync(TimeSpan.FromSeconds(10), Ct));
		await exec.DisposeAsync();
		await forward.DisposeAsync();
		string rest = await StreamReading.ReadTextToEndAsync(exec.Stream, TimeSpan.FromSeconds(5), Ct);
		Assert.True(rest is "" or "started\n", $"Unexpected data after the dispose: '{rest}'.");
	}

	private sealed class ForeignTransport : IDeviceTransport
	{
		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable() => string.Empty;

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class FakeCapabilityContext(IDeviceTransport transport) : DeviceCapabilityContext
	{
		public override string DeviceType => "linux";

		public override TransportDescriptor Transport { get; } = TransportDescriptor.ForSshLike();

		public override IDeviceTransport DeviceTransport => transport;

		public override ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
			where TCapability : class => ValueTask.FromResult<TCapability?>(null);
	}
}
