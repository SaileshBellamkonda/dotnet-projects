// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connection;
using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>
/// Starts shells, commands and subsystems on the session channels of a client.
/// </summary>
/// <remarks>
/// <para>
/// A terminal and environment variables are asked for before the start. A refused terminal stops the start, a refused
/// variable does not. The start waits for the server's answer, and cancelling the wait closes the channel. A shell or
/// command has its standard error stream asked for before the start, so that nothing of it is lost.
/// </para>
/// <para>
/// The end of a program is read from <c>exit-status</c> or <c>exit-signal</c>, the first of which counts; a channel that
/// closes without one has an unknown end, which is not a success. It is read on the channels of a connection a client
/// made; on another channel every end is unknown. A request for <c>xon-xoff</c> flow control is ignored. A subsystem
/// talks over the channel's stream.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.1 to 6.10; RFC 4335 section 3.
/// </para>
/// </remarks>
public sealed class SshSessionClient : ISshSessionClient
{
	/// <inheritdoc/>
	public ValueTask<ISshRemoteProgram> StartShellAsync(ISshChannel channel, SshSessionRequest? request = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channel);

		return StartProgramAsync(channel, SshSessionRequests.Shell(), request, "The server refused to start the shell.", cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<ISshRemoteProgram> StartCommandAsync(ISshChannel channel, string command, SshSessionRequest? request = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channel);
		ArgumentNullException.ThrowIfNull(command);

		return StartProgramAsync(channel, SshSessionRequests.Command(command), request, "The server refused to start the command.", cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask StartSubsystemAsync(ISshChannel channel, string name, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channel);
		ArgumentException.ThrowIfNullOrEmpty(name);

		try
		{
			if (!await channel.SendRequestAsync(SshSessionRequests.Subsystem(name), cancellationToken).ConfigureAwait(false))
			{
				throw new SshException("The server refused the subsystem.");
			}
		}
		catch (OperationCanceledException)
		{
			// The server may still start it, and nobody would be there to talk to it.
			await channel.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	private static async ValueTask<ISshRemoteProgram> StartProgramAsync(
		ISshChannel channel,
		SshRequest start,
		SshSessionRequest? request,
		string refusal,
		CancellationToken cancellationToken)
	{
		// All are made before the first is sent, so that a value that cannot be sent leaves the channel as it was.
		SshRequest? terminal = request?.Terminal is SshTerminalRequest asked ? SshSessionRequests.PseudoTerminal(asked) : null;
		SshRequest[] variables = request is null
			? []
			: [.. request.Environment.Select(static variable => SshSessionRequests.EnvironmentVariable(variable.Key, variable.Value))];

		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			// Asked for before the start: what arrives for a stream nobody asked for is discarded.
			_ = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);

			if (terminal is SshRequest pseudoTerminal
				&& !await channel.SendRequestAsync(pseudoTerminal, cancellationToken).ConfigureAwait(false))
			{
				throw new SshException("The server refused the terminal.");
			}

			foreach (SshRequest variable in variables)
			{
				// Each is answered before the next, so that the server never holds many. A refusal stops nothing.
				await channel.SendRequestAsync(variable, cancellationToken).ConfigureAwait(false);
			}

			if (!await channel.SendRequestAsync(start, cancellationToken).ConfigureAwait(false))
			{
				throw new SshException(refusal);
			}
		}
		catch
		{
			// The channel was taken over, and there is no program to hand it back with.
			await channel.DisposeAsync().ConfigureAwait(false);

			throw;
		}

		return new SshRemoteProgram(channel, (channel as SshClientChannel)?.Report);
	}
}
