// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>
/// Starts a shell, a command or a subsystem on a server.
/// </summary>
/// <remarks>
/// <para>
/// Each takes an open <c>session</c> channel, from a connection or a pool, on which nothing has been started. All members
/// are safe to call from several threads at once, for different channels.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.1 to 6.5.
/// </para>
/// </remarks>
public interface ISshSessionClient
{
	/// <summary>Starts the user's shell.</summary>
	/// <param name="channel">The session channel. The program takes it over.</param>
	/// <param name="request">The terminal and environment, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the program, which the caller disposes.</returns>
	/// <exception cref="SshException">Thrown when the server refuses the terminal or the start.</exception>
	ValueTask<ISshRemoteProgram> StartShellAsync(ISshChannel channel, SshSessionRequest? request = null, CancellationToken cancellationToken = default);

	/// <summary>Starts a command.</summary>
	/// <param name="channel">The session channel. The program takes it over.</param>
	/// <param name="command">The command, which the server's side interprets.</param>
	/// <param name="request">The terminal and environment, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the program, which the caller disposes.</returns>
	/// <exception cref="SshException">Thrown when the server refuses the terminal or the command.</exception>
	ValueTask<ISshRemoteProgram> StartCommandAsync(ISshChannel channel, string command, SshSessionRequest? request = null, CancellationToken cancellationToken = default);

	/// <summary>Starts a subsystem, after which the channel carries its protocol.</summary>
	/// <param name="channel">The session channel, which stays the caller's.</param>
	/// <param name="name">The subsystem name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the server has started it.</returns>
	/// <exception cref="SshException">Thrown when the server refuses it.</exception>
	ValueTask StartSubsystemAsync(ISshChannel channel, string name, CancellationToken cancellationToken = default);
}
