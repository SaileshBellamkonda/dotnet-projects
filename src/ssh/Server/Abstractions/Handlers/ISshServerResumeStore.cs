// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The keeper of the sessions that can outlive their connection: their secrets, the logins that started them, their byte
/// counts and what is kept to send again.
/// </summary>
/// <remarks>
/// <para>
/// A handler of a channel type reads what the client sent and asks the keeper to start or to attach a session. The keeper
/// does the rest over the open request, which it accepts or refuses. A server that runs its network side in a process of
/// its own gives the handler a keeper in <see cref="ISshServerSessionOpenRequest.ResumeStore"/>: the sessions are then
/// kept by its other process, and the one the handler runs in holds none of them.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerResumeStore
{
	/// <summary>Starts a session and accepts the channel of the request.</summary>
	/// <param name="request">The open of the channel.</param>
	/// <param name="replaySize">How many bytes the client keeps and asks the server to keep, which the keeper judges.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the session has left the connection of the request.</returns>
	/// <exception cref="SshChannelOpenException">Thrown when the channel is refused.</exception>
	ValueTask StartAsync(ISshServerSessionOpenRequest request, uint replaySize, CancellationToken cancellationToken = default);

	/// <summary>Attaches the channel of the request to a session of the same login.</summary>
	/// <param name="request">The open of the channel.</param>
	/// <param name="attach">What the client offers, or <see langword="null"/> where what it sent is not an open of this kind.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the session has left the connection of the request.</returns>
	/// <exception cref="SshChannelOpenException">Thrown when the channel is refused.</exception>
	ValueTask AttachAsync(ISshServerSessionOpenRequest request, SshServerResumeAttach? attach, CancellationToken cancellationToken = default);
}
