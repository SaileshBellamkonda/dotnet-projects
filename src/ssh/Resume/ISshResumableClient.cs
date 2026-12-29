// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;

namespace GoldBull.Ssh.Resume;

/// <summary>
/// Starts shells and commands that can be resumed.
/// </summary>
/// <remarks>
/// <para>
/// Each session has its own connection, made with the host's <see cref="ISshClient"/>.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.
/// </para>
/// </remarks>
public interface ISshResumableClient
{
	/// <summary>Connects and starts a shell.</summary>
	/// <param name="identity">What to connect to, which is used again at each resume.</param>
	/// <param name="request">The terminal and environment, or <see langword="null"/> for neither.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the session.</returns>
	/// <exception cref="SshChannelOpenException">Thrown when the server refuses the session.</exception>
	ValueTask<ISshResumableSession> StartShellAsync(SshConnectionIdentity identity, SshSessionRequest? request = null, CancellationToken cancellationToken = default);

	/// <summary>Connects and starts a command.</summary>
	/// <param name="identity">What to connect to, which is used again at each resume.</param>
	/// <param name="command">The command.</param>
	/// <param name="request">The terminal and environment, or <see langword="null"/> for neither.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the session.</returns>
	/// <exception cref="SshChannelOpenException">Thrown when the server refuses the session.</exception>
	ValueTask<ISshResumableSession> StartCommandAsync(SshConnectionIdentity identity, string command, SshSessionRequest? request = null, CancellationToken cancellationToken = default);
}
