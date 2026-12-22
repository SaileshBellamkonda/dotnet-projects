// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
/// closes without one has an unknown end, which is not a success. A request for <c>xon-xoff</c> flow control is
/// ignored. A subsystem talks over the channel's stream.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.1 to 6.10; RFC 4335 section 3.
/// </para>
/// </remarks>
public sealed class SshSessionClient : ISshSessionClient
{
	/// <inheritdoc/>
	public ValueTask<ISshRemoteProgram> StartShellAsync(ISshChannel channel, SshSessionRequest? request = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshRemoteProgram> StartCommandAsync(ISshChannel channel, string command, SshSessionRequest? request = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask StartSubsystemAsync(ISshChannel channel, string name, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
