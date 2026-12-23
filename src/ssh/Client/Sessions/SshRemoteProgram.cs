// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>A shell or command that was started on a channel.</summary>
/// <remarks>Specification: RFC 4254 sections 6.5, 6.7, 6.9 and 6.10; RFC 4335 section 3.</remarks>
internal sealed class SshRemoteProgram : ISshRemoteProgram
{
	public SshRemoteProgram(ISshChannel channel, ISshSessionExitSource? report)
	{
		Channel = channel;
		Completion = EndAsync(channel, report);
	}

	public ISshChannel Channel { get; }

	public Task<SshSessionExit> Completion { get; }

	public async ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) =>
		await Channel.SendRequestAsync(SshSessionRequests.WindowChange(size), cancellationToken).ConfigureAwait(false);

	public async ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) =>
		await Channel.SendRequestAsync(SshSessionRequests.Signal(signalName), cancellationToken).ConfigureAwait(false);

	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) =>
		Channel.SendRequestAsync(SshSessionRequests.Break(length), cancellationToken);

	public ValueTask DisposeAsync() => Channel.DisposeAsync();

	private static async Task<SshSessionExit> EndAsync(ISshChannel channel, ISshSessionExitSource? report)
	{
		await channel.Closed.ConfigureAwait(false);

		if (report?.ProgramExit is SshSessionExit exit)
		{
			return exit;
		}

		await ThrowIfLostAsync(channel).ConfigureAwait(false);

		return new SshSessionExit();
	}

	// A closed channel sends nothing, and why it refuses tells whether it is the connection that is gone.
	private static async Task ThrowIfLostAsync(ISshChannel channel)
	{
		try
		{
			await channel.SendRequestAsync(new SshRequest(SshSessionRequestNames.SIGNAL, default, WantReply: false)).ConfigureAwait(false);
		}
		catch (SshDisconnectedException)
		{
			throw;
		}
		catch (SshException)
		{
			// The channel closed and the connection is up: the server did not say how the program ended.
		}
		catch (ObjectDisposedException)
		{
			// The caller closed the program before the server said how it ended.
		}
	}
}
