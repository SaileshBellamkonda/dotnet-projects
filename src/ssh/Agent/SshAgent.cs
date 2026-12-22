// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An agent: it holds private keys, signs with them for its clients and never hands them out.
/// </summary>
/// <remarks>
/// <para>
/// The key types of the registry parse the keys that clients add, and its signature algorithms decide what an RSA or a
/// DSA key signs with. Requests of one connection are answered in the order they arrive. A request that is not known or
/// cannot be done is answered with failure and the connection stays; a message longer than
/// <see cref="SshAgentOptions.MaximumMessageLength"/> or of length zero closes the connection. A key is disposed, which
/// clears its private part, when it is removed, when its lifetime ends and when the agent is disposed. The buffers that
/// held it are zeroed. A locked agent lists no key and signs nothing; adding fails and removing works. After a wrong
/// passphrase the next attempt waits one second longer for each failure in a row.
/// </para>
/// <para>
/// All members are safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 3, 5 and 10.
/// </para>
/// </remarks>
public sealed class SshAgent : IAsyncDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshAgent"/> class with no key.</summary>
	/// <param name="registry">The key types and signature algorithms the agent works with.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="registry"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when an extension name has no <c>@domain</c> part or two extensions have the same name.
	/// </exception>
	public SshAgent(ISshRegistry registry, SshAgentOptions? options = null) => throw new NotImplementedException();

	/// <summary>Serves one connection until the client ends it.</summary>
	/// <param name="connection">The connection, which the agent disposes when it has served it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task"/> that completes when the connection has ended, also when the agent closed it for a message it
	/// does not read.
	/// </returns>
	public Task ServeAsync(ISshDuplex connection, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Accepts the connections of an endpoint and serves them side by side.</summary>
	/// <param name="listener">The endpoint. The caller keeps owning it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the listener has been disposed.</returns>
	public Task ServeAsync(ISshAgentListener listener, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Stops the agent: it closes its connections and disposes its keys.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the keys are cleared.</returns>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
