// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The read pump against the in-process server. These tests move large outputs, so they run alone in the process (no other test competes for the processor).
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ReadPumpTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task LargeOutput_ArrivesCompleteAndInOrder()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await ReadPumpScenarios.NoDataIsLostAsync(server, 120_000, Ct);
	}

	[Fact]
	public async Task MultiByteCharacters_SplitOverPackets_AreReassembled()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await ReadPumpScenarios.PartialUtf8IsReassembledAsync(server, Ct);
	}

	[Fact]
	public async Task UnreadFlood_IsCutOffAtTheLimit_AndTheConnectionIsTornDown()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await ReadPumpScenarios.FloodIsCutOffAtTheLimitAsync(server, 16 * 1024, Ct);
	}

	[Fact]
	public async Task ReaderThatKeepsUp_NeverReachesTheLimit()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await ReadPumpScenarios.ReaderThatKeepsUpNeverOverflowsAsync(server, Ct);
	}
}

/// <summary>
/// Cancellation and timeouts against in-process and silent servers.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class CancellationTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task CancelledWait_ReturnsWithinOneSecond_AndTheTransportStaysUsable()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await CancellationScenarios.CancelledWaitReturnsPromptlyAsync(server, Ct);
	}

	[Fact]
	public async Task AlreadyCancelledConnect_OpensNoSocket()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await CancellationScenarios.AlreadyCancelledConnectOpensNoSocketAsync(server);
	}

	[Fact]
	public async Task CancelledConnect_ToASilentServer_ReturnsWithinOneSecond() => await CancellationScenarios.CancelledConnectReturnsPromptlyAsync(Ct);

	[Fact]
	public async Task SilentServer_IsAConnectTimeout() => await CancellationScenarios.SilentServerIsAConnectTimeoutAsync(Ct);

	[Fact]
	public async Task RefusedConnection_IsAConnectionFailure() => await CancellationScenarios.RefusedConnectionIsAConnectionFailureAsync(Ct);
}
