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
