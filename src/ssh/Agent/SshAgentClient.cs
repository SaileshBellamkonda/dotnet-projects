// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The client of an agent: it lists the keys the agent holds and has the agent sign with them.
/// </summary>
/// <remarks>
/// <para>
/// It connects when first used and sends one request at a time. A reply that is too long, too late or damaged fails the
/// request and closes the connection; the next request connects again. All members are safe to call from several
/// threads at once.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 3 and 5.
/// </para>
/// </remarks>
public sealed class SshAgentClient : IAsyncDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshAgentClient"/> class.</summary>
	/// <param name="connector">What reaches the agent.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connector"/> is <see langword="null"/>.</exception>
	public SshAgentClient(ISshAgentConnector connector, SshAgentClientOptions? options = null) => throw new NotImplementedException();

	/// <summary>Gets the keys the agent holds.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns a signer for each key, in the order of the agent. They work as long
	/// as this client is not disposed.
	/// </returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.DeviceUnavailable"/> when the agent cannot be reached or does not answer in
	/// time, with <see cref="SshKeyFailure.LimitExceeded"/> for a reply or a number of keys above the limits and with
	/// <see cref="SshKeyFailure.Malformed"/> for a damaged reply.
	/// </exception>
	public ValueTask<IReadOnlyList<SshAgentIdentity>> GetIdentitiesAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Closes the connection to the agent.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when it is closed.</returns>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
