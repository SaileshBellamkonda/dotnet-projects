// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Gives connections whose channels the broker carries, or connections of its own when sharing does not apply.
/// </summary>
/// <remarks>
/// <para>
/// With sharing off, and for a target that forwards, it connects itself and never touches the endpoint. When the broker
/// goes away, the calls of its connections fail with a lost connection; nothing is sent a second time.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.
/// </para>
/// </remarks>
public sealed class SshBrokerClient
{
	/// <summary>Creates a client.</summary>
	/// <param name="options">Its settings.</param>
	/// <param name="direct">What makes a connection that is not shared.</param>
	/// <param name="targets">What gives the credentials of a connection that is not shared.</param>
	/// <param name="identityCheck">What checks the endpoint, or <see langword="null"/> for the built-in check.</param>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="options"/>, <paramref name="direct"/> or <paramref name="targets"/> is
	/// <see langword="null"/>.
	/// </exception>
	public SshBrokerClient(SshBrokerOptions options, ISshClient direct, ISshBrokerTargetResolver targets, ISshBrokerIdentityCheck? identityCheck = null) =>
		throw new NotImplementedException();

	/// <summary>Gives a connection to a target.</summary>
	/// <param name="target">What the connection is to.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the connection. Disposing it closes its channels and leaves a
	/// shared connection to others.
	/// </returns>
	/// <exception cref="SshBrokerException">
	/// Thrown when the endpoint is not the current user's, nothing answers there or the broker refuses the target.
	/// </exception>
	public ValueTask<ISshConnection> ConnectAsync(SshBrokerTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
