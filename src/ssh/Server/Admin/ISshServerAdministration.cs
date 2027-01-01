// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// Administers a running server: lists, watches and ends sessions, reloads the configuration and drains.
/// </summary>
/// <remarks>
/// <para>
/// It is a service of the host and opens no network endpoint; an <see cref="ISshAdministrationTransport"/> makes it
/// reachable from elsewhere. Every action is authorized by the <see cref="ISshAdministrationAuthorizer"/> and audited,
/// whether it is carried out or refused. The calls can run at the same time.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1.
/// </para>
/// </remarks>
public interface ISshServerAdministration
{
	/// <summary>Lists the sessions.</summary>
	/// <param name="principal">Who asks.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns one entry for each connection.</returns>
	/// <exception cref="SshAdministrationDeniedException">Thrown when the action is not allowed.</exception>
	ValueTask<IReadOnlyList<SshServerConnectionInfo>> ListSessionsAsync(SshAdminPrincipal principal, CancellationToken cancellationToken = default);

	/// <summary>Watches the output of a session.</summary>
	/// <param name="principal">Who asks.</param>
	/// <param name="connectionId">The connection, as in the list of sessions.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the watch, or <see langword="null"/> when no such connection
	/// exists.
	/// </returns>
	/// <exception cref="SshAdministrationDeniedException">
	/// Thrown when the action is not allowed, or the watch policy refuses this session.
	/// </exception>
	ValueTask<ISshSessionWatch?> WatchAsync(SshAdminPrincipal principal, string connectionId, CancellationToken cancellationToken = default);

	/// <summary>Ends a session: its connection is disconnected and its programs end.</summary>
	/// <param name="principal">Who asks.</param>
	/// <param name="connectionId">The connection, as in the list of sessions.</param>
	/// <param name="description">Why, told to the client, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when no such connection exists.</returns>
	/// <exception cref="SshAdministrationDeniedException">Thrown when the action is not allowed.</exception>
	ValueTask<bool> TerminateAsync(SshAdminPrincipal principal, string connectionId, string? description = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the configuration again and uses it for the connections accepted from then on.</summary>
	/// <param name="principal">Who asks.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the new configuration is in force.</returns>
	/// <remarks>
	/// The configuration is what <see cref="SshServerAdministrationOptions.Reconfigure"/> sets up. It is checked as a
	/// whole before any of it is used, and connections that exist keep theirs, also at a later key exchange. Its limits
	/// on new connections and on attempts apply at once, and the built-in guard keeps what it counted. State that a
	/// plug-in holds starts anew where the plug-in is made anew. A server that was never started refuses a reload, as its
	/// start reads the configuration of its host.
	/// </remarks>
	/// <exception cref="SshAdministrationDeniedException">Thrown when the action is not allowed.</exception>
	/// <exception cref="SshServerReloadException">
	/// Thrown when the new configuration is invalid or none can be read, or the server has not started, drains or has
	/// stopped; the old one stays in force.
	/// </exception>
	ValueTask ReloadAsync(SshAdminPrincipal principal, CancellationToken cancellationToken = default);

	/// <summary>Stops accepting connections and ends those that exist.</summary>
	/// <param name="principal">Who asks.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when no connection is left.</returns>
	/// <remarks>
	/// Connections that have not authenticated are disconnected at once, and new session channels and new requests to
	/// listen for TCP or Unix socket forwarding are refused; what is forwarded already, a cancel and new forwarding connects are as before.
	/// The others may end by themselves until <see cref="SshServerAdministrationOptions.DrainTimeout"/> has passed, then they are
	/// disconnected. Cancelling ends the wait of the caller, not the drain. A drained server accepts nothing until the
	/// host starts it again.
	/// </remarks>
	/// <exception cref="SshAdministrationDeniedException">Thrown when the action is not allowed.</exception>
	ValueTask DrainAsync(SshAdminPrincipal principal, CancellationToken cancellationToken = default);
}
