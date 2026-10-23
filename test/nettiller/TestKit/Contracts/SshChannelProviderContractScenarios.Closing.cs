// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using static GoldBull.NetTiller.TestKit.Contracts.SshChannelContractSupport;

namespace GoldBull.NetTiller.TestKit.Contracts;

public static partial class SshChannelProviderContractScenarios
{
	private static async Task DisposeOfARunningChannelIsBoundedAndFreesItsSlotAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, 3, cancellationToken);
		RequireExec(session);
		ISshChannel channel = await session.Provider.OpenExecAsync(session.Device.HoldCommand, cancellationToken: cancellationToken);
		long wall = Stopwatch.GetTimestamp();

		await ContractCheck.CompletesWithinAsync(channel.DisposeAsync().AsTask(), Bounded, "DisposeAsync of a channel whose command still runs", cancellationToken);
		await ContractCheck.CompletesWithinAsync(channel.DisposeAsync().AsTask(), Bounded, "DisposeAsync of the same channel a second time", cancellationToken);

		ContractCheck.Within(Stopwatch.GetElapsedTime(wall), Bounded + Bounded, "disposing a running channel twice");
		await ReadsEndOrFailWithoutHangingAsync(channel.Stream, "the stream of a disposed channel", cancellationToken);
		await AssertBudgetIsWholeAsync(session, "after a running channel was disposed", cancellationToken);
	}

	private static async Task DisposeAfterTheConnectionWasClosedNeverThrowsOrHangsAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);
		List<ISshChannel> channels = await OpenHoldersAsync(session, 2, cancellationToken);
		if (session.Provider.Capabilities.SupportsDirectTcpIp && await session.Device.StartTcpEchoServiceAsync(cancellationToken) is { } target)
		{
			channels.Add(await session.Provider.OpenDirectTcpIpAsync(target.Host, target.Port, cancellationToken: cancellationToken));
		}

		// The owner of a lease closes the connection first and disposes the channels afterwards.
		await session.EndLeaseAsync(cancellationToken);

		foreach (ISshChannel channel in channels)
		{
			await ContractCheck.DoesNotThrowAsync(() => channel.DisposeAsync().AsTask(), $"DisposeAsync of a {channel.Kind} channel after the connection was closed");
			await ContractCheck.CompletesWithinAsync(channel.DisposeAsync().AsTask(), Bounded, $"a second DisposeAsync of a {channel.Kind} channel after the connection was closed", cancellationToken);
			await ReadsEndOrFailWithoutHangingAsync(channel.Stream, $"the stream of a {channel.Kind} channel disposed after the connection was closed", cancellationToken);
		}
	}

	private static async Task OpenAfterTheConnectionWasClosedFailsAsAConnectionFailureAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);
		await session.EndLeaseAsync(cancellationToken);

		_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(
			async () => await session.Provider.OpenExecAsync(session.Device.EchoCommand("late"), cancellationToken: cancellationToken),
			Bounded,
			"OpenExecAsync after the connection was closed",
			cancellationToken);
		if (session.Provider.Capabilities.SupportsDirectTcpIp)
		{
			SshChannelTarget target = session.Device.RefusedTarget;
			_ = await ContractCheck.ThrowsWithinAsync<DeviceConnectionException>(
				async () => await session.Provider.OpenDirectTcpIpAsync(target.Host, target.Port, cancellationToken: cancellationToken),
				Bounded,
				"OpenDirectTcpIpAsync after the connection was closed",
				cancellationToken);
		}
	}

	// Reads a stream of a channel that was closed: the contract allows the end of the stream or a failure, never a wait without end.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A closed channel may end its stream or fail the read with a connection or disposal error; the scenario only asks that the read ends.")]
	private static async Task ReadsEndOrFailWithoutHangingAsync(Stream stream, string subject, CancellationToken cancellationToken)
	{
		try
		{
			_ = await ReadToEndAsync(stream, Bounded, subject, cancellationToken);
		}
		catch (Exception ex) when (ex is not ContractViolationException and not OperationCanceledException)
		{
			_ = ex;
		}
	}
}
