// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// An open request of a session channel, with what a server offers the handler of an
/// <see cref="ISshServerSessionChannelHandler"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISshChannelOpenRequest.AcceptAsync"/> accepts the channel as a session channel. It asks the policies to
/// open a session, unless <see cref="AuthorizeAttachAsync"/> has allowed an attach, and it records the channel.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 5.1 and 6; RFC 4253 section 11.1.
/// </para>
/// </remarks>
public interface ISshServerSessionOpenRequest : ISshChannelOpenRequest
{
	/// <summary>Gets the authenticated user of the connection.</summary>
	/// <value>The user and how they authenticated.</value>
	SshAuthenticatedUser User { get; }

	/// <summary>Gets the identifier of the connection.</summary>
	/// <value>The one of its logs, audit events and entry in the list of connections.</value>
	string ConnectionId { get; }

	/// <summary>Gets what takes the audit events of the connection.</summary>
	/// <value>It fills in what an event leaves unset about the connection, also after the connection has ended.</value>
	ISshAuditRecorder Audit { get; }

	/// <summary>Gets the sessions of the server that can outlive their connection.</summary>
	/// <value>One set for each server, the same on every connection and after a reload.</value>
	ISshServerDetachableSessions Sessions { get; }

	/// <summary>Gets a value indicating whether the connection ended because its transport was lost.</summary>
	/// <value>
	/// <see langword="true"/> once the connection has ended without either side saying that it ends it, and the server
	/// is not stopping or draining.
	/// </value>
	bool IsTransportLost { get; }

	/// <summary>Gets the keeper of the sessions that can outlive their connection, where it is not the handler's own.</summary>
	/// <value><see langword="null"/> where the handler keeps them itself.</value>
	ISshServerResumeStore? ResumeStore { get; }

	/// <summary>Counts a failed attempt against the client, as a failed authentication counts.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the attempt is counted.</returns>
	ValueTask RecordFailedAttemptAsync(CancellationToken cancellationToken = default);

	/// <summary>Runs the rules and programs of a session of this connection over a channel the caller provides.</summary>
	/// <param name="channel">
	/// What the program reads and writes, and where its end is reported. Its <see cref="ISshChannel.ChannelType"/> is
	/// <c>session</c>, and its <see cref="ISshChannel.Closed"/> completes when the session is over.
	/// </param>
	/// <returns>
	/// The session, whose handlers go on the accepted channel. <see cref="ISshServerHostedSession.RunAsync"/> is called
	/// once for every session made, also when the channel is then not accepted: it releases what the session holds.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="channel"/> is <see langword="null"/>.</exception>
	ISshServerHostedSession HostSession(ISshChannel channel);

	/// <summary>
	/// Asks the policies, and an approver where one is needed, whether the connection may take over a session that runs.
	/// </summary>
	/// <param name="session">A session that <see cref="HostSession"/> of this server made.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the decision. The policies are asked to open a session and to make
	/// the request that started the program, for this connection, and about the command that runs where a key forces one.
	/// An approval given before does not count.
	/// </returns>
	ValueTask<SshSessionAttachDecision> AuthorizeAttachAsync(ISshServerHostedSession session, CancellationToken cancellationToken = default);

	/// <summary>Moves a session to this connection, whose policies and audit it is under from here on.</summary>
	/// <param name="session">The session an attach was allowed for.</param>
	/// <returns>The handlers of the channel that is accepted next, which take no request that starts a program.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when no attach of the session was allowed, when the user of this connection did not authenticate as the one
	/// that started it, or while the connection that holds the session is still up: a connection takes over a session only
	/// once the one before it has ended.
	/// </exception>
	IReadOnlyList<ISshChannelRequestHandler> Attach(ISshServerHostedSession session);
}
