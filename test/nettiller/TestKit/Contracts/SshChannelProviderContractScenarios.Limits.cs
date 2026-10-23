// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using static GoldBull.NetTiller.TestKit.Contracts.SshChannelContractSupport;

namespace GoldBull.NetTiller.TestKit.Contracts;

public static partial class SshChannelProviderContractScenarios
{
	private static async Task OpenOfAnUnsupportedKindFailsBeforeAnyNetworkUseAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		SshChannelCapabilities capabilities = session.Provider.Capabilities;
		SshChannelTarget target = session.Device.RefusedTarget;
		List<(string Kind, Func<Task> Open)> unsupported = [];
		if (!capabilities.SupportsExec)
		{
			unsupported.Add(("exec", async () => await session.Provider.OpenExecAsync(session.Device.EchoCommand("never"), cancellationToken: cancellationToken)));
		}

		if (!capabilities.SupportsSubsystem)
		{
			unsupported.Add(("subsystem", async () => await session.Provider.OpenSubsystemAsync("netconf", cancellationToken: cancellationToken)));
		}

		if (!capabilities.SupportsDirectTcpIp)
		{
			unsupported.Add(("direct-tcpip", async () => await session.Provider.OpenDirectTcpIpAsync(target.Host, target.Port, cancellationToken: cancellationToken)));
		}

		ContractCheck.Requires(unsupported.Count > 0, "The provider supports every kind of channel.");
		int? before = session.Device.ChannelRequestsSeen;

		foreach ((string kind, Func<Task> open) in unsupported)
		{
			_ = await ContractCheck.ThrowsWithinAsync<DeviceUnsupportedException>(open, Bounded, $"opening an unsupported {kind} channel (the refusal must come at once)", cancellationToken);
		}

		ContractCheck.Equal(before, session.Device.ChannelRequestsSeen, "the number of channel requests that reached the device (an unsupported kind must be refused before the network is used)");
		if (capabilities.SupportsExec)
		{
			await AssertBudgetIsWholeAsync(session, "after refused opens of an unsupported kind", cancellationToken);
		}
	}

	private static async Task OpenBeyondTheBudgetFailsAtOnceAndAClosedChannelGivesItsSlotBackAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		const int budget = 3;
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, budget, cancellationToken);
		RequireExec(session);
		List<ISshChannel> holders = await OpenHoldersAsync(session, budget - 1, cancellationToken);
		try
		{
			_ = await ContractCheck.ThrowsWithinAsync<DeviceBusyException>(
				async () => await session.Provider.OpenExecAsync(session.Device.EchoCommand("beyond"), cancellationToken: cancellationToken),
				TimeSpan.FromSeconds(1),
				"opening a command channel beyond the budget (the shell counts as one; the refusal must come at once and never wait for a slot)",
				cancellationToken);

			if (session.Provider.Capabilities.SupportsDirectTcpIp)
			{
				SshChannelTarget target = session.Device.RefusedTarget;
				_ = await ContractCheck.ThrowsWithinAsync<DeviceBusyException>(
					async () => await session.Provider.OpenDirectTcpIpAsync(target.Host, target.Port, cancellationToken: cancellationToken),
					TimeSpan.FromSeconds(1),
					"opening a forwarded channel beyond the budget (the refusal must come at once)",
					cancellationToken);
			}

			await holders[0].DisposeAsync();
			holders.RemoveAt(0);
			await using ISshChannel again = await OpenWhenASlotIsFreeAsync(session, session.Device.HoldCommand, SlotReturn, "reopening after a channel was closed", cancellationToken);
			_ = await ContractCheck.ThrowsWithinAsync<DeviceBusyException>(
				async () => await session.Provider.OpenExecAsync(session.Device.EchoCommand("beyond again"), cancellationToken: cancellationToken),
				TimeSpan.FromSeconds(1),
				"opening beyond the budget after the slot was reused (the refusal must come at once)",
				cancellationToken);
		}
		finally
		{
			await DisposeAllAsync(holders);
		}
	}

	private static async Task OpenConcurrentlyNeverExceedsTheBudgetAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		const int budget = 4;
		const int attempts = 12;
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, budget, cancellationToken);
		RequireExec(session);

		Task<object>[] opens =
		[
			.. Enumerable.Range(0, attempts).Select(_ => Task.Run(
				async () =>
				{
					try
					{
						return (object)await session.Provider.OpenExecAsync(session.Device.HoldCommand, cancellationToken: cancellationToken);
					}
					catch (DeviceBusyException busy)
					{
						return busy;
					}
				},
				cancellationToken)),
		];
		object[] results = await ContractCheck.CompletesWithinAsync(Task.WhenAll(opens), Arrival, "twelve concurrent opens against a budget of four", cancellationToken);
		List<ISshChannel> opened = [.. results.OfType<ISshChannel>()];
		try
		{
			ContractCheck.Equal(budget - 1, opened.Count, "the number of channels that opened beside the shell");
			ContractCheck.Equal(attempts - (budget - 1), results.OfType<DeviceBusyException>().Count(), "the number of opens refused with DeviceBusyException");
		}
		finally
		{
			await DisposeAllAsync(opened);
		}
	}

	private static async Task OpenWithInvalidArgumentsThrowsBeforeTheBudgetIsTouchedAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);
		int? before = session.Device.ChannelRequestsSeen;

		_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(async () => await session.Provider.OpenExecAsync(" ", cancellationToken: cancellationToken), Bounded, "OpenExecAsync with a blank command", cancellationToken);
		_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(
			async () => await session.Provider.OpenExecAsync(session.Device.EchoCommand("x"), new SshChannelOptions { OpenTimeout = TimeSpan.Zero }, cancellationToken),
			Bounded,
			"OpenExecAsync with a zero OpenTimeout",
			cancellationToken);
		_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(
			async () => await session.Provider.OpenExecAsync(session.Device.EchoCommand("x"), new SshChannelOptions { MaxBufferedBytes = 0 }, cancellationToken),
			Bounded,
			"OpenExecAsync with a zero MaxBufferedBytes",
			cancellationToken);
		if (session.Provider.Capabilities.SupportsDirectTcpIp)
		{
			_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(async () => await session.Provider.OpenDirectTcpIpAsync("127.0.0.1", 0, cancellationToken: cancellationToken), Bounded, "OpenDirectTcpIpAsync with port 0", cancellationToken);
			_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(async () => await session.Provider.OpenDirectTcpIpAsync("127.0.0.1", 70000, cancellationToken: cancellationToken), Bounded, "OpenDirectTcpIpAsync with port 70000", cancellationToken);
			_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(async () => await session.Provider.OpenDirectTcpIpAsync(string.Empty, 22, cancellationToken: cancellationToken), Bounded, "OpenDirectTcpIpAsync with an empty host", cancellationToken);
		}

		ContractCheck.Equal(before, session.Device.ChannelRequestsSeen, "the number of channel requests that reached the device (invalid arguments must be rejected before the network is used)");
		await AssertBudgetIsWholeAsync(session, "after rejected arguments", cancellationToken);
	}

	private static async Task OpenWithACancelledTokenThrowsAndTakesNoSlotAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(async () => await session.Provider.OpenExecAsync(session.Device.EchoCommand("never"), cancellationToken: cancelled.Token), Bounded, "OpenExecAsync with a cancelled token", cancellationToken);
		if (session.Provider.Capabilities.SupportsDirectTcpIp)
		{
			SshChannelTarget target = session.Device.RefusedTarget;
			_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(async () => await session.Provider.OpenDirectTcpIpAsync(target.Host, target.Port, cancellationToken: cancelled.Token), Bounded, "OpenDirectTcpIpAsync with a cancelled token", cancellationToken);
		}

		await AssertBudgetIsWholeAsync(session, "after cancelled opens", cancellationToken);
	}

	private static async Task ReadCancelledReturnsWithinOneSecondAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);

		await using ISshChannel channel = await session.Provider.OpenExecAsync(session.Device.HoldCommand, cancellationToken: cancellationToken);
		byte[] first = await ReadExactlyAsync(channel.Stream, "started\n".Length, "the first line of the holding command", cancellationToken);
		ContractCheck.EqualText("started\n", System.Text.Encoding.UTF8.GetString(first), "the first line of the holding command");
		using CancellationTokenSource cancel = new();
		cancel.CancelAfter(TimeSpan.FromMilliseconds(150));
		long wall = Stopwatch.GetTimestamp();

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(
			async () => await channel.Stream.ReadExactlyAsync(new byte[16], cancel.Token),
			TimeSpan.FromMilliseconds(150) + TimeSpan.FromSeconds(1),
			"a read cancelled after 150 ms (the cancellation must be observed within a second)",
			cancellationToken);

		ContractCheck.Within(Stopwatch.GetElapsedTime(wall), TimeSpan.FromMilliseconds(150) + TimeSpan.FromSeconds(1), "a read cancelled after 150 ms");
	}

	private static async Task OverflowClosesTheChannelAndTheNextReadReportsTheLimitAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		const int limit = 64 * 1024;
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, 2, cancellationToken);
		RequireExec(session);

		await using ISshChannel flooded = await session.Provider.OpenExecAsync(session.Device.FloodCommand(20_000_000), new SshChannelOptions { MaxBufferedBytes = limit }, cancellationToken);

		// Nobody reads. The budget leaves room for this one channel beside the shell, so a slot comes back only when the provider has closed the flooded channel at its limit.
		await using ISshChannel next = await OpenWhenASlotIsFreeAsync(session, session.Device.EchoCommand("ok"), Arrival, "waiting for the provider to close the flooded channel", cancellationToken);
		string answer = await ReadTextToEndAsync(next.Stream, "the output of a command on the same connection", cancellationToken);
		ContractCheck.EqualText("ok\n", answer, "the output of a command on the same connection (the overflow of one channel must not touch the others)");

		long received = 0;
		DeviceOutputLimitExceededException? failure = null;
		byte[] buffer = new byte[8192];
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(Arrival);
		try
		{
			while (true)
			{
				int read = await flooded.Stream.ReadAsync(buffer, deadline.Token);
				if (read <= 0)
				{
					break;
				}

				received += read;
			}
		}
		catch (DeviceOutputLimitExceededException exceeded)
		{
			failure = exceeded;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw ContractCheck.Fail("Reading the flooded channel did not end within 30 s.");
		}

		DeviceOutputLimitExceededException exception = failure
			?? throw ContractCheck.Fail($"Reading the flooded channel ended after {received} bytes without a DeviceOutputLimitExceededException (the output was truncated silently).");
		ContractCheck.Equal(limit, exception.Limit, "DeviceOutputLimitExceededException.Limit");
		ContractCheck.True(received <= limit, $"{received} bytes were returned before the failure, more than the limit of {limit}.");
	}
}
