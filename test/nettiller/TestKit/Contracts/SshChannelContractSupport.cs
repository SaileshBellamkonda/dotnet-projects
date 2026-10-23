// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The shared steps of the channel scenarios: opening sessions and holders, and reading channel streams with a bound on every wait.
/// </summary>
internal static class SshChannelContractSupport
{
	/// <summary>The longest a scenario waits for something that must happen; it bounds a failure only.</summary>
	internal static readonly TimeSpan Arrival = TimeSpan.FromSeconds(30);

	/// <summary>How long a call that the contract says is bounded may take.</summary>
	internal static readonly TimeSpan Bounded = TimeSpan.FromSeconds(5);

	/// <summary>How long a slot may take to come back after a channel was closed (a real server counts a channel until its command has ended).</summary>
	internal static readonly TimeSpan SlotReturn = TimeSpan.FromSeconds(15);

	/// <summary>The channel budget scenarios use when they need room for a few channels beside the shell.</summary>
	internal const int ROOMY_BUDGET = 4;

	/// <summary>Opens a session on the harness.</summary>
	/// <param name="harness">The harness.</param>
	/// <param name="budget">The channel budget, the shell included.</param>
	/// <param name="cancellationToken">A token that abandons the open.</param>
	/// <returns>The session; its teardown does not throw.</returns>
	internal static async ValueTask<ISshChannelProviderContractSession> OpenAsync(ISshChannelProviderContractHarness harness, int budget, CancellationToken cancellationToken) =>
		new GuardedSshChannelProviderContractSession(await harness.OpenAsync(budget, cancellationToken));

	/// <summary>Ends the scenario as not applicable unless the provider can open command channels.</summary>
	/// <param name="session">The session.</param>
	internal static void RequireExec(ISshChannelProviderContractSession session) =>
		ContractCheck.Requires(session.Provider.Capabilities.SupportsExec, "The provider does not open command channels (SupportsExec is false).");

	/// <summary>Ends the scenario as not applicable unless the provider can open forwarded TCP channels.</summary>
	/// <param name="session">The session.</param>
	internal static void RequireDirectTcpIp(ISshChannelProviderContractSession session) =>
		ContractCheck.Requires(session.Provider.Capabilities.SupportsDirectTcpIp, "The provider does not open forwarded TCP channels (SupportsDirectTcpIp is false).");

	/// <summary>Reads a stream to its end with a bound on the whole read.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="timeout">The longest time to wait for the end.</param>
	/// <param name="subject">What is read, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The bytes read.</returns>
	/// <exception cref="ContractViolationException">The stream did not end in time.</exception>
	internal static async Task<byte[]> ReadToEndAsync(Stream stream, TimeSpan timeout, string subject, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		using MemoryStream received = new();
		byte[] buffer = new byte[8192];
		try
		{
			while (true)
			{
				int read = await stream.ReadAsync(buffer, deadline.Token);
				if (read <= 0)
				{
					return received.ToArray();
				}

				await received.WriteAsync(buffer.AsMemory(0, read), deadline.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw ContractCheck.Fail($"{subject}: the stream did not end within {timeout.TotalSeconds:0} s ({received.Length} bytes were read).");
		}
	}

	/// <summary>Reads a stream to its end and decodes it as UTF-8.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="subject">What is read, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The text.</returns>
	internal static async Task<string> ReadTextToEndAsync(Stream stream, string subject, CancellationToken cancellationToken) =>
		Encoding.UTF8.GetString(await ReadToEndAsync(stream, Arrival, subject, cancellationToken));

	/// <summary>Reads exactly a number of bytes with a bound on the whole read.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="count">The number of bytes.</param>
	/// <param name="subject">What is read, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The bytes.</returns>
	/// <exception cref="ContractViolationException">The bytes did not arrive in time or the stream ended first.</exception>
	internal static async Task<byte[]> ReadExactlyAsync(Stream stream, int count, string subject, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(Arrival);
		byte[] buffer = new byte[count];
		try
		{
			await stream.ReadExactlyAsync(buffer, deadline.Token);
			return buffer;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw ContractCheck.Fail($"{subject}: {count} bytes did not arrive within {Arrival.TotalSeconds:0} s.");
		}
		catch (EndOfStreamException)
		{
			throw ContractCheck.Fail($"{subject}: the stream ended before {count} bytes arrived.");
		}
	}

	/// <summary>Opens command channels that hold their slot.</summary>
	/// <param name="session">The session.</param>
	/// <param name="count">How many.</param>
	/// <param name="cancellationToken">A token that abandons the opens.</param>
	/// <returns>The open channels.</returns>
	internal static async Task<List<ISshChannel>> OpenHoldersAsync(ISshChannelProviderContractSession session, int count, CancellationToken cancellationToken)
	{
		List<ISshChannel> channels = [];
		try
		{
			for (int i = 0; i < count; i++)
			{
				channels.Add(await session.Provider.OpenExecAsync(session.Device.HoldCommand, cancellationToken: cancellationToken));
			}
		}
		catch
		{
			await DisposeAllAsync(channels);
			throw;
		}

		return channels;
	}

	/// <summary>Disposes channels, ignoring any failure: the scenarios that check disposal do it themselves.</summary>
	/// <param name="channels">The channels.</param>
	/// <returns>A task that completes when every channel was disposed.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup after a scenario must not hide the failure of the scenario.")]
	internal static async Task DisposeAllAsync(IEnumerable<ISshChannel> channels)
	{
		foreach (ISshChannel channel in channels)
		{
			try
			{
				await channel.DisposeAsync();
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}
	}

	/// <summary>Opens a command channel, retrying while the budget or the device has no slot, until one opens or the time runs out.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">The command.</param>
	/// <param name="timeout">The longest time to retry.</param>
	/// <param name="subject">What is opened, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the retries.</param>
	/// <returns>The channel.</returns>
	/// <exception cref="ContractViolationException">No slot came back in time.</exception>
	internal static async Task<ISshChannel> OpenWhenASlotIsFreeAsync(ISshChannelProviderContractSession session, string command, TimeSpan timeout, string subject, CancellationToken cancellationToken)
	{
		long start = Stopwatch.GetTimestamp();
		while (true)
		{
			try
			{
				return await session.Provider.OpenExecAsync(command, cancellationToken: cancellationToken);
			}
			catch (DeviceBusyException) when (Stopwatch.GetElapsedTime(start) < timeout)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
			}
			catch (DeviceBusyException)
			{
				throw ContractCheck.Fail($"{subject}: no slot came back within {timeout.TotalSeconds:0} s.");
			}
		}
	}

	/// <summary>Asserts that the budget is whole: as many holders as the budget leaves beside the shell can be opened, and one more is refused.</summary>
	/// <param name="session">The session.</param>
	/// <param name="subject">What was done before, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the opens.</param>
	/// <returns>A task that completes when the check passed.</returns>
	internal static async Task AssertBudgetIsWholeAsync(ISshChannelProviderContractSession session, string subject, CancellationToken cancellationToken)
	{
		int room = session.Provider.Capabilities.MaxConcurrentChannels - 1;
		List<ISshChannel> holders = [];
		try
		{
			for (int i = 0; i < room; i++)
			{
				holders.Add(await OpenWhenASlotIsFreeAsync(session, session.Device.HoldCommand, SlotReturn, $"{subject}: opening channel {i + 1} of {room} beside the shell", cancellationToken));
			}

			_ = await ContractCheck.ThrowsWithinAsync<DeviceBusyException>(
				async () => await session.Provider.OpenExecAsync(session.Device.HoldCommand, cancellationToken: cancellationToken),
				TimeSpan.FromSeconds(1),
				$"{subject}: opening a channel beyond the budget",
				cancellationToken);
		}
		finally
		{
			await DisposeAllAsync(holders);
		}
	}
}
