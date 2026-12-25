// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Turns a target into what a connection is made with: its credentials and its host key policy.
/// </summary>
/// <remarks>
/// <para>
/// It runs in the process that makes the connection, so the credentials never leave it.
/// </para>
/// <para>
/// A client chooses every member of the target, and any process of the user can be a client. An implementation therefore
/// MUST bind each credential profile, the default one included, to the hosts, ports, users and host key policies it may
/// be used with, and return no identity for any other combination. Otherwise a process could name a server of its own
/// and be sent a password. Each host key policy it returns trusts only keys already known for that host.
/// </para>
/// <para>
/// It is asked for every client. An open connection is given to a client only when the identity has the credentials that
/// opened it: the same host, port, user and expected host key, and methods that are each an
/// <see cref="Client.Authentication.ISshComparableAuthenticationMethod"/> and say the same. An identity with any other
/// method, such as a password, gets a connection of its own each time.
/// </para>
/// <para>
/// The broker asks no question, so the identity works without one. The broker also refuses an identity that has no
/// <see cref="SshConnectionIdentity.Credentials"/> or no <see cref="SshConnectionIdentity.HostTrust"/> of its own, or
/// whose host trust has an <see cref="Client.Authentication.SshHostTrust.UnknownKeys"/> policy.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshBrokerTargetResolver
{
	/// <summary>Resolves a target.</summary>
	/// <param name="target">What is asked for; a client chose it, so it is checked like any input.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the identity, or <see langword="null"/> to refuse the target.
	/// </returns>
	ValueTask<SshConnectionIdentity?> ResolveAsync(SshBrokerTarget target, CancellationToken cancellationToken = default);
}
