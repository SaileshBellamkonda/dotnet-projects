// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The channels a lease opens beside its shell through <see cref="ISshChannelProvider"/>: exec, port forwarding, the refusal of a subsystem, the budget, and the bound on buffered output.
/// </summary>
internal static class ChannelScenarios
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);

	/// <summary>The provider reports what it can open.</summary>
	internal static void CapabilitiesAreReported(ISshChannelProvider provider, int budget)
	{
		Assert.True(provider.Capabilities.SupportsExec);
		Assert.True(provider.Capabilities.SupportsDirectTcpIp);
		Assert.False(provider.Capabilities.SupportsSubsystem);
		Assert.Equal(budget, provider.Capabilities.MaxConcurrentChannels);
		Assert.True(provider.Capabilities.Supports(SshChannelKind.Exec));
		Assert.False(provider.Capabilities.Supports(SshChannelKind.Subsystem));
	}

	/// <summary>A command's standard output and exit status arrive, and the stream ends.</summary>
	internal static async Task ExecReturnsOutputAndStatusAsync(ISshChannelProvider provider, string command, string expectedOutput, int expectedStatus, CancellationToken cancellationToken)
	{
		await using ISshChannel channel = await provider.OpenExecAsync(command, cancellationToken: cancellationToken);

		string output = await StreamReading.ReadTextToEndAsync(channel.Stream, _timeout, cancellationToken);
		SshChannelExit exit = await channel.WaitForExitAsync(cancellationToken);

		Assert.Equal(SshChannelKind.Exec, channel.Kind);
		Assert.Equal(expectedOutput, output);
		Assert.Equal(expectedStatus, exit.ExitStatus);
		Assert.Null(exit.ExitSignal);
	}

	/// <summary>A command that writes to standard error and standard output returns both, separately, and its non-zero status.</summary>
	internal static async Task ExecSeparatesStandardErrorAsync(ISshChannelProvider provider, CancellationToken cancellationToken)
	{
		await using ISshChannel channel = await provider.OpenExecAsync("sh -c 'echo out-text; echo err-text 1>&2; exit 3'", cancellationToken: cancellationToken);
		Assert.NotNull(channel.ErrorStream);

		Task<string> output = StreamReading.ReadTextToEndAsync(channel.Stream, _timeout, cancellationToken);
		Task<string> error = StreamReading.ReadTextToEndAsync(channel.ErrorStream!, _timeout, cancellationToken);
		string[] both = await Task.WhenAll(output, error);
		SshChannelExit exit = await channel.WaitForExitAsync(cancellationToken);

		Assert.Equal("out-text\n", both[0]);
		Assert.Equal("err-text\n", both[1]);
		Assert.Equal(3, exit.ExitStatus);
	}

	/// <summary>Standard input reaches the command, and completing the writing direction ends it (the end-of-file a sink waits for).</summary>
	internal static async Task ExecStandardInputEndsWithCompleteWritingAsync(ISshChannelProvider provider, string command, CancellationToken cancellationToken)
	{
		byte[] payload = [.. Enumerable.Range(0, 70_000).Select(static i => (byte)('a' + (i % 26)))];
		await using ISshChannel channel = await provider.OpenExecAsync(command, cancellationToken: cancellationToken);

		Task<byte[]> echoed = StreamReading.ReadToEndAsync(channel.Stream, _timeout, cancellationToken);
		await channel.Stream.WriteAsync(payload, cancellationToken);
		await channel.CompleteWritingAsync(cancellationToken);
		await channel.CompleteWritingAsync(cancellationToken);
		byte[] received = await echoed;
		SshChannelExit exit = await channel.WaitForExitAsync(cancellationToken);

		Assert.Equal(payload, received);
		Assert.Equal(0, exit.ExitStatus);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await channel.Stream.WriteAsync(payload.AsMemory(0, 1), cancellationToken));
	}

	/// <summary>
	/// A TCP connection through the device echoes what is written, and completing the writing direction ends the whole channel: the SSH library closes a forwarded connection when the local end
	/// finishes writing, so there is no half-close on this kind of channel.
	/// </summary>
	internal static async Task DirectTcpIpCarriesBytesBothWaysAsync(ISshChannelProvider provider, string targetHost, int targetPort, CancellationToken cancellationToken)
	{
		byte[] payload = [.. Enumerable.Range(0, 200_000).Select(static i => (byte)(i % 251))];
		await using ISshChannel channel = await provider.OpenDirectTcpIpAsync(targetHost, targetPort, cancellationToken: cancellationToken);

		Task<byte[]> echoed = StreamReading.ReadExactlyAsync(channel.Stream, payload.Length, _timeout, cancellationToken);
		await channel.Stream.WriteAsync(payload, cancellationToken);
		byte[] received = await echoed;
		await channel.CompleteWritingAsync(cancellationToken);
		await channel.CompleteWritingAsync(cancellationToken);
		byte[] rest = await StreamReading.ReadToEndAsync(channel.Stream, _timeout, cancellationToken);
		SshChannelExit exit = await channel.WaitForExitAsync(cancellationToken);

		Assert.Equal(SshChannelKind.DirectTcpIp, channel.Kind);
		Assert.Null(channel.ErrorStream);
		Assert.Equal(payload, received);
		Assert.Empty(rest);
		Assert.Null(exit.ExitStatus);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await channel.Stream.WriteAsync(payload.AsMemory(0, 1), cancellationToken));
	}

	/// <summary>A target the device refuses to connect to ends the stream without data instead of hanging.</summary>
	internal static async Task DirectTcpIpToARefusedTargetEndsTheStreamAsync(ISshChannelProvider provider, string targetHost, int targetPort, CancellationToken cancellationToken)
	{
		await using ISshChannel channel = await provider.OpenDirectTcpIpAsync(targetHost, targetPort, cancellationToken: cancellationToken);

		byte[] received;
		try
		{
			received = await StreamReading.ReadToEndAsync(channel.Stream, _timeout, cancellationToken);
		}
		catch (DeviceConnectionException)
		{
			received = [];
		}

		Assert.Empty(received);
	}

	/// <summary>A subsystem cannot be opened: the refusal says so without touching the network and leaves the budget alone.</summary>
	internal static async Task SubsystemIsUnsupportedAsync(SshShellTransport transport, CancellationToken cancellationToken)
	{
		int before = transport.Connection.OpenChannels;

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await transport.Channels.OpenSubsystemAsync("netconf", cancellationToken: cancellationToken));

		Assert.Contains("subsystem", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(before, transport.Connection.OpenChannels);
	}

	/// <summary>
	/// A channel beyond the budget (the shell counts as one) is refused at once, not queued behind the library's unbounded wait, and a closed channel gives its slot back.
	/// </summary>
	internal static async Task BudgetRefusesAtOnceAndSlotsComeBackAsync(SshShellTransport transport, string holdingCommand, CancellationToken cancellationToken)
	{
		SshChannelProvider provider = transport.Channels;
		int extra = provider.Capabilities.MaxConcurrentChannels - 1;
		List<ISshChannel> open = [];
		try
		{
			for (int i = 0; i < extra; i++)
			{
				open.Add(await provider.OpenExecAsync(holdingCommand, cancellationToken: cancellationToken));
			}

			Assert.Equal(provider.Capabilities.MaxConcurrentChannels, transport.Connection.OpenChannels);

			Stopwatch watch = Stopwatch.StartNew();
			DeviceBusyException failure = await Assert.ThrowsAsync<DeviceBusyException>(async () => await provider.OpenExecAsync(holdingCommand, cancellationToken: cancellationToken));
			watch.Stop();
			Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"The refusal took {watch.Elapsed.TotalMilliseconds:0} ms.");
			Assert.Contains("channels", failure.Message, StringComparison.Ordinal);
			_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await provider.OpenDirectTcpIpAsync("127.0.0.1", 9, cancellationToken: cancellationToken));

			await open[0].DisposeAsync();
			open.RemoveAt(0);
			Assert.True(await StreamReading.PollAsync(() => transport.Connection.OpenChannels == provider.Capabilities.MaxConcurrentChannels - 1, TimeSpan.FromSeconds(10), cancellationToken));

			await using ISshChannel again = await provider.OpenExecAsync(holdingCommand, cancellationToken: cancellationToken);
			Assert.Equal(provider.Capabilities.MaxConcurrentChannels, transport.Connection.OpenChannels);
		}
		finally
		{
			foreach (ISshChannel channel in open)
			{
				await channel.DisposeAsync();
			}
		}

		Assert.True(await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(10), cancellationToken), "A slot was not given back.");
	}

	/// <summary>A channel whose output nobody reads is closed at its limit, reports it on the next read, gives its slot back, and does not touch the shell.</summary>
	internal static async Task OverflowClosesOnlyTheChannelAsync(SshShellTransport transport, string floodingCommand, int limit, CancellationToken cancellationToken)
	{
		SshChannelProvider provider = transport.Channels;
		await using ISshChannel channel = await provider.OpenExecAsync(floodingCommand, new SshChannelOptions { MaxBufferedBytes = limit }, cancellationToken);

		Assert.True(await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(20), cancellationToken), "The flooded channel was not closed.");
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(async () => await StreamReading.ReadToEndAsync(channel.Stream, _timeout, cancellationToken));
		Assert.Equal(limit, failure.Limit);

		Assert.True(transport.IsAlive);
		await AuthenticationScenarios.AssertShellAnswersAsync(transport, cancellationToken);
	}

	/// <summary>Disposing a channel that still runs is bounded, ends its streams and returns its slot.</summary>
	internal static async Task DisposeOfARunningChannelIsBoundedAsync(SshShellTransport transport, string holdingCommand, CancellationToken cancellationToken)
	{
		ISshChannel channel = await transport.Channels.OpenExecAsync(holdingCommand, cancellationToken: cancellationToken);
		Assert.Equal(2, transport.Connection.OpenChannels);

		Stopwatch watch = Stopwatch.StartNew();
		await channel.DisposeAsync();
		await channel.DisposeAsync();
		watch.Stop();

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"The dispose took {watch.Elapsed.TotalSeconds:0.0} s.");
		Assert.True(await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(10), cancellationToken));
		string rest = await StreamReading.ReadTextToEndAsync(channel.Stream, TimeSpan.FromSeconds(5), cancellationToken);
		Assert.True(rest is "" or "started\n", $"Unexpected data after the dispose: '{rest}'.");
	}

	/// <summary>A read that is cancelled returns within a second and leaves the channel usable.</summary>
	internal static async Task CancelledReadReturnsPromptlyAsync(ISshChannelProvider provider, string holdingCommand, CancellationToken cancellationToken)
	{
		await using ISshChannel channel = await provider.OpenExecAsync(holdingCommand, cancellationToken: cancellationToken);
		byte[] first = await StreamReading.ReadExactlyAsync(channel.Stream, "started\n".Length, _timeout, cancellationToken);
		Assert.Equal("started\n", Encoding.UTF8.GetString(first));
		using CancellationTokenSource cancel = new();
		cancel.CancelAfter(TimeSpan.FromMilliseconds(150));

		Stopwatch watch = Stopwatch.StartNew();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await channel.Stream.ReadExactlyAsync(new byte[16], cancel.Token));
		watch.Stop();

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"The cancelled read took {watch.Elapsed.TotalMilliseconds:0} ms.");
		await channel.CompleteWritingAsync(cancellationToken);
	}

	/// <summary>Opening a channel on a transport that was closed is a connection failure and takes no slot.</summary>
	internal static async Task OpenAfterCloseIsAConnectionFailureAsync(SshShellTransport transport, CancellationToken cancellationToken)
	{
		SshChannelProvider provider = transport.Channels;
		await transport.DisposeAsync();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await provider.OpenExecAsync("echo late", cancellationToken: cancellationToken));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await provider.OpenDirectTcpIpAsync("127.0.0.1", 9, cancellationToken: cancellationToken));
	}

	/// <summary>Several channels opened at the same time each get their own output.</summary>
	internal static async Task ConcurrentOpensAreIndependentAsync(ISshChannelProvider provider, int count, CancellationToken cancellationToken)
	{
		Task<string>[] runs = [.. Enumerable.Range(0, count).Select(async index =>
		{
			await using ISshChannel channel = await provider.OpenExecAsync($"echo channel-{index}", cancellationToken: cancellationToken);
			return await StreamReading.ReadTextToEndAsync(channel.Stream, _timeout, cancellationToken);
		})];

		string[] outputs = await Task.WhenAll(runs);

		Assert.Equal(Enumerable.Range(0, count).Select(static index => $"channel-{index}\n"), outputs);
	}

	/// <summary>A wrong argument is a programming error reported before the budget is touched.</summary>
	internal static async Task InvalidArgumentsAreRejectedBeforeTheBudgetAsync(SshShellTransport transport, CancellationToken cancellationToken)
	{
		SshChannelProvider provider = transport.Channels;
		int before = transport.Connection.OpenChannels;

		_ = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await provider.OpenExecAsync(" ", cancellationToken: cancellationToken));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await provider.OpenDirectTcpIpAsync("127.0.0.1", 0, cancellationToken: cancellationToken));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await provider.OpenDirectTcpIpAsync("127.0.0.1", 70000, cancellationToken: cancellationToken));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await provider.OpenDirectTcpIpAsync(string.Empty, 22, cancellationToken: cancellationToken));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await provider.OpenExecAsync("echo", new SshChannelOptions { OpenTimeout = TimeSpan.Zero }, cancellationToken));
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(async () => await provider.OpenExecAsync("echo", new SshChannelOptions { MaxBufferedBytes = 0 }, cancellationToken));

		Assert.Equal(before, transport.Connection.OpenChannels);
	}
}
