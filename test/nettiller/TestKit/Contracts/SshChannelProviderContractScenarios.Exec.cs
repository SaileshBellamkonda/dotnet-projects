// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.TestKit.Contracts.SshChannelContractSupport;

namespace GoldBull.NetTiller.TestKit.Contracts;

public static partial class SshChannelProviderContractScenarios
{
	private static async Task CapabilitiesAreStableAndMatchTheBudgetAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		SshChannelCapabilities first = session.Provider.Capabilities;
		SshChannelCapabilities second = session.Provider.Capabilities;

		ContractCheck.Equal(first, second, "Capabilities read twice (they do not change during the life of the lease)");
		ContractCheck.Equal(ROOMY_BUDGET, first.MaxConcurrentChannels, "MaxConcurrentChannels (the budget the connection was configured with, the shell included)");
		ContractCheck.Equal(first.SupportsExec, first.Supports(SshChannelKind.Exec), "Supports(Exec) against SupportsExec");
		ContractCheck.Equal(first.SupportsDirectTcpIp, first.Supports(SshChannelKind.DirectTcpIp), "Supports(DirectTcpIp) against SupportsDirectTcpIp");
	}

	private static async Task ExecReturnsOutputAndExitStatusAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);

		await using (ISshChannel echo = await session.Provider.OpenExecAsync(session.Device.EchoCommand("hello there"), cancellationToken: cancellationToken))
		{
			string output = await ReadTextToEndAsync(echo.Stream, "the standard output of the echo command", cancellationToken);
			Stream error = ContractCheck.NotNull(echo.ErrorStream, "ErrorStream of an exec channel");
			byte[] errorBytes = await ReadToEndAsync(error, Arrival, "the standard error of the echo command", cancellationToken);
			SshChannelExit exit = await ContractCheck.CompletesWithinAsync(echo.WaitForExitAsync(cancellationToken).AsTask(), Arrival, "WaitForExitAsync after the output ended", cancellationToken);

			ContractCheck.Equal(SshChannelKind.Exec, echo.Kind, "Kind of an exec channel");
			ContractCheck.EqualText("hello there\n", output, "the standard output");
			ContractCheck.Equal(0, errorBytes.Length, "the number of bytes on the standard error of a command that wrote none");
			ContractCheck.Equal(0, exit.ExitStatus, "ExitStatus of a command that succeeded");
			ContractCheck.Null(exit.ExitSignal, "ExitSignal of a command that exited");
		}

		await using ISshChannel failing = await session.Provider.OpenExecAsync(session.Device.ExitCommand(7), cancellationToken: cancellationToken);
		string nothing = await ReadTextToEndAsync(failing.Stream, "the standard output of a command that prints nothing", cancellationToken);
		SshChannelExit failure = await ContractCheck.CompletesWithinAsync(failing.WaitForExitAsync(cancellationToken).AsTask(), Arrival, "WaitForExitAsync after the output ended", cancellationToken);

		ContractCheck.EqualText(string.Empty, nothing, "the standard output of a command that prints nothing");
		ContractCheck.Equal(7, failure.ExitStatus, "ExitStatus of a command that exited with 7");
	}

	private static async Task ExecSeparatesStandardErrorAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);
		string command = session.Device.OutputAndErrorCommand(3) ?? throw ContractCheck.NotApplicable("The device has no separate standard error.");

		await using ISshChannel channel = await session.Provider.OpenExecAsync(command, cancellationToken: cancellationToken);
		Stream error = ContractCheck.NotNull(channel.ErrorStream, "ErrorStream of an exec channel");
		string[] both = await Task.WhenAll(ReadTextToEndAsync(channel.Stream, "the standard output", cancellationToken), ReadTextToEndAsync(error, "the standard error", cancellationToken));
		SshChannelExit exit = await ContractCheck.CompletesWithinAsync(channel.WaitForExitAsync(cancellationToken).AsTask(), Arrival, "WaitForExitAsync after the streams ended", cancellationToken);

		ContractCheck.EqualText("out-text\n", both[0], "the standard output");
		ContractCheck.EqualText("err-text\n", both[1], "the standard error");
		ContractCheck.Equal(3, exit.ExitStatus, "ExitStatus");
	}

	private static async Task ExecStandardInputEndsWithCompleteWritingAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);
		byte[] payload = [.. Enumerable.Range(0, 70_000).Select(static i => (byte)('a' + (i % 26)))];

		await using ISshChannel channel = await session.Provider.OpenExecAsync(session.Device.CatCommand, cancellationToken: cancellationToken);
		Task<byte[]> echoed = ReadToEndAsync(channel.Stream, Arrival, "the echo of the standard input", cancellationToken);
		await channel.Stream.WriteAsync(payload, cancellationToken);
		await channel.CompleteWritingAsync(cancellationToken);
		await ContractCheck.DoesNotThrowAsync(() => channel.CompleteWritingAsync(cancellationToken).AsTask(), "CompleteWritingAsync a second time (calling it twice is harmless)");
		byte[] received = await echoed;
		SshChannelExit exit = await ContractCheck.CompletesWithinAsync(channel.WaitForExitAsync(cancellationToken).AsTask(), Arrival, "WaitForExitAsync after the input was completed", cancellationToken);

		ContractCheck.EqualBytes(payload, received, "the bytes the command echoed");
		ContractCheck.Equal(0, exit.ExitStatus, "ExitStatus of the command that ended with its input");
		_ = await ContractCheck.ThrowsAnyWithinAsync(async () => await channel.Stream.WriteAsync(payload.AsMemory(0, 1), cancellationToken), Bounded, "a write after CompleteWritingAsync (writing after this call fails)", cancellationToken);
	}

	private static async Task ExecReportsTheSignalThatEndedTheCommandAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireExec(session);
		string command = session.Device.SignalCommand("TERM") ?? throw ContractCheck.NotApplicable("The device cannot report the signal that ended a command.");

		await using ISshChannel channel = await session.Provider.OpenExecAsync(command, cancellationToken: cancellationToken);
		_ = await ReadToEndAsync(channel.Stream, Arrival, "the standard output of the command that was ended by a signal", cancellationToken);
		SshChannelExit exit = await ContractCheck.CompletesWithinAsync(channel.WaitForExitAsync(cancellationToken).AsTask(), Arrival, "WaitForExitAsync after the output ended", cancellationToken);

		ContractCheck.Equal("TERM", exit.ExitSignal, "ExitSignal (the name without the SIG prefix)");
		ContractCheck.Null(exit.ExitStatus, "ExitStatus of a command that was ended by a signal");
	}

	private static async Task ExecConcurrentOpensAreIndependentAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		const int budget = 8;
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, budget, cancellationToken);
		RequireExec(session);

		Task<string>[] runs =
		[
			.. Enumerable.Range(0, budget - 1).Select(async index =>
			{
				await using ISshChannel channel = await session.Provider.OpenExecAsync(session.Device.EchoCommand($"channel-{index}"), cancellationToken: cancellationToken);
				return await ReadTextToEndAsync(channel.Stream, $"the output of channel {index}", cancellationToken);
			}),
		];
		string[] outputs = await Task.WhenAll(runs);

		for (int index = 0; index < outputs.Length; index++)
		{
			ContractCheck.EqualText($"channel-{index}\n", outputs[index], $"the output of the concurrently opened channel {index}");
		}
	}

	private static async Task DirectTcpIpCarriesBytesBothWaysAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireDirectTcpIp(session);
		SshChannelTarget target = await session.Device.StartTcpEchoServiceAsync(cancellationToken) ?? throw ContractCheck.NotApplicable("The device offers no TCP echo service to forward to.");
		byte[] payload = [.. Enumerable.Range(0, 200_000).Select(static i => (byte)(i % 251))];

		await using ISshChannel channel = await session.Provider.OpenDirectTcpIpAsync(target.Host, target.Port, cancellationToken: cancellationToken);
		Task<byte[]> echoed = ReadExactlyAsync(channel.Stream, payload.Length, "the echo through the forwarded connection", cancellationToken);
		await channel.Stream.WriteAsync(payload, cancellationToken);
		byte[] received = await echoed;
		await channel.CompleteWritingAsync(cancellationToken);
		await ContractCheck.DoesNotThrowAsync(() => channel.CompleteWritingAsync(cancellationToken).AsTask(), "CompleteWritingAsync a second time (calling it twice is harmless)");
		byte[] rest = await ReadToEndAsync(channel.Stream, Arrival, "what follows the echo once the writing was completed", cancellationToken);
		SshChannelExit exit = await ContractCheck.CompletesWithinAsync(channel.WaitForExitAsync(cancellationToken).AsTask(), Arrival, "WaitForExitAsync after the channel ended", cancellationToken);

		ContractCheck.Equal(SshChannelKind.DirectTcpIp, channel.Kind, "Kind of a forwarded connection");
		ContractCheck.Null(channel.ErrorStream, "ErrorStream of a forwarded connection");
		ContractCheck.EqualBytes(payload, received, "the bytes echoed through the forwarded connection");
		ContractCheck.Equal(0, rest.Length, "the number of bytes after the echo");
		ContractCheck.Null(exit.ExitStatus, "ExitStatus of a forwarded connection (it reports none)");
		ContractCheck.Null(exit.ExitSignal, "ExitSignal of a forwarded connection (it reports none)");
		_ = await ContractCheck.ThrowsAnyWithinAsync(async () => await channel.Stream.WriteAsync(payload.AsMemory(0, 1), cancellationToken), Bounded, "a write after CompleteWritingAsync (writing after this call fails)", cancellationToken);
	}

	private static async Task DirectTcpIpToARefusedTargetEndsTheStreamAsync(ISshChannelProviderContractHarness harness, CancellationToken cancellationToken)
	{
		await using ISshChannelProviderContractSession session = await OpenAsync(harness, ROOMY_BUDGET, cancellationToken);
		RequireDirectTcpIp(session);
		SshChannelTarget target = session.Device.RefusedTarget;

		ISshChannel opened;
		try
		{
			opened = await session.Provider.OpenDirectTcpIpAsync(target.Host, target.Port, cancellationToken: cancellationToken);
		}
		catch (Exception ex) when (ex is DeviceBusyException or DeviceConnectionException and not DeviceConnectTimeoutException)
		{
			// A library that learns of the refusal while it opens the channel fails the open instead of ending the stream.
			return;
		}

		await using ISshChannel channel = opened;
		byte[] received;
		try
		{
			received = await ReadToEndAsync(channel.Stream, Arrival, "a connection to a target that refuses", cancellationToken);
		}
		catch (DeviceConnectionException)
		{
			received = [];
		}

		ContractCheck.Equal(0, received.Length, "the number of bytes from a target that refuses the connection");
	}
}
