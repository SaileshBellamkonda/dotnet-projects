// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Shares authenticated connections between the processes of one user, through a local endpoint.
/// </summary>
/// <remarks>
/// <para>
/// A client reaches only the channels it opened, and no message carries a credential, a key or a session identifier.
/// Disposing the broker ends its endpoint and its connections.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5, RFC 4251 section 5 and RFC 9987 section 10.
/// </para>
/// </remarks>
public sealed class SshBroker : IAsyncDisposable
{
	/// <summary>Creates a broker.</summary>
	/// <param name="options">Its settings.</param>
	/// <param name="client">What makes the connections.</param>
	/// <param name="targets">What gives the credentials of a target.</param>
	/// <param name="identityCheck">What checks peers and endpoints, or <see langword="null"/> for the built-in check.</param>
	/// <param name="audit">Where refusals are recorded, or <see langword="null"/> for nowhere.</param>
	/// <param name="timeProvider">The clock of the idle time, or <see langword="null"/> for the system's.</param>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="options"/>, <paramref name="client"/> or <paramref name="targets"/> is
	/// <see langword="null"/>.
	/// </exception>
	public SshBroker(
		SshBrokerOptions options,
		ISshClient client,
		ISshBrokerTargetResolver targets,
		ISshBrokerIdentityCheck? identityCheck = null,
		ISshAuditSink? audit = null,
		TimeProvider? timeProvider = null) => throw new NotImplementedException();

	/// <summary>Makes the endpoint and serves clients, unless sharing is off.</summary>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the endpoint takes clients.</returns>
	/// <exception cref="SshBrokerException">
	/// Thrown when another broker answers at the endpoint, or the name is taken by something that is not a stale
	/// endpoint of the current user.
	/// </exception>
	public ValueTask StartAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
