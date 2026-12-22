// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Checks who is at the other end of the broker endpoint.
/// </summary>
/// <remarks>
/// <para>
/// The built-in check asks the operating system for the user of the peer and the owner of the endpoint. A check that
/// throws counts as a refusal.
/// </para>
/// <para>
/// Specification: RFC 9987 section 10.
/// </para>
/// </remarks>
public interface ISshBrokerIdentityCheck
{
	/// <summary>Says whether a connected peer runs as the current user.</summary>
	/// <param name="connection">The stream to the peer, from which nothing was read yet.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns whether it does.</returns>
	ValueTask<bool> IsSameUserAsync(Stream connection, CancellationToken cancellationToken = default);

	/// <summary>Says whether an existing endpoint belongs to the current user.</summary>
	/// <param name="endpoint">The path of the socket or the name of the pipe.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns whether it does.</returns>
	ValueTask<bool> IsOwnEndpointAsync(string endpoint, CancellationToken cancellationToken = default);
}
