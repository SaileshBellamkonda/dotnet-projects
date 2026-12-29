// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The connection's side of one run of a client authentication method.
/// </summary>
/// <remarks>
/// <para>
/// A method sends one request and reads replies until the server answered it, and only then sends another.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5 and 7; RFC 8308 section 3.1.
/// </para>
/// </remarks>
public interface ISshClientAuthenticationContext : ISshAuthenticationContext
{
	/// <summary>Gets the name of the server.</summary>
	/// <value>As the caller gave it.</value>
	string HostName { get; }

	/// <summary>Gets the port of the server.</summary>
	/// <value>As the caller gave it.</value>
	int Port { get; }

	/// <summary>Gets what the server announced, such as the signature algorithms it accepts.</summary>
	/// <value>Name and value of each extension; empty when the server sent none. The values are untrusted.</value>
	IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; }

	/// <summary>Gets the public key algorithms the client has registered, in the order it prefers them.</summary>
	/// <value>Their names; empty when the client does not say.</value>
	/// <remarks>
	/// <para>
	/// A method signs with <c>ssh-rsa</c>, which uses SHA-1, only when that name is among them, as it is once the legacy
	/// algorithms were added.
	/// </para>
	/// <para>
	/// Specification: RFC 8332 section 3.3.
	/// </para>
	/// </remarks>
	IReadOnlyList<string> PublicKeyAlgorithms => [];

	/// <summary>Says whether the client may sign with a key under a signature algorithm.</summary>
	/// <param name="algorithm">The signature algorithm.</param>
	/// <param name="publicKey">The public key blob.</param>
	/// <returns><see langword="false"/> when a security profile does not allow the algorithm or the key.</returns>
	bool AllowsKey(string algorithm, ReadOnlyMemory<byte> publicKey) => true;

	/// <summary>Gets the authentication options of the client, such as the limits a method keeps to.</summary>
	/// <value>The configured options. A method reads them and does not change them.</value>
	SshClientAuthenticationOptions Options { get; }

	/// <summary>Sends an authentication request of the method.</summary>
	/// <param name="methodFields">
	/// The encoded fields that follow the method name. The libraries add the user name, service name and method name.
	/// The buffer is read before the returned task completes and can hold secrets, so the caller zeroes it then.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the request has been accepted for sending.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the last request has not been answered.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	ValueTask SendRequestAsync(ReadOnlyMemory<byte> methodFields, CancellationToken cancellationToken = default);

	/// <summary>Waits for the server's next reply.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reply.</returns>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection has ended, also because the server sent a message the method did not declare.
	/// </exception>
	ValueTask<SshAuthenticationReply> ReceiveAsync(CancellationToken cancellationToken = default);

	/// <summary>Gives up the open request, to which the server sends no answer.</summary>
	/// <remarks>
	/// <para>
	/// For a method that cannot go on where the server waits for its next message, as after a client's GSS-API error
	/// token. The method then sends a new request or returns, and the libraries go on as they do after a failure. An
	/// answer the server sends all the same is taken for that of the next request. Nothing happens when no request is
	/// waiting for an answer. The default does nothing.
	/// </para>
	/// <para>
	/// Specification: RFC 4252 section 5.1; RFC 4462 sections 3.4 and 3.9.
	/// </para>
	/// </remarks>
	void AbandonRequest()
	{
	}
}
