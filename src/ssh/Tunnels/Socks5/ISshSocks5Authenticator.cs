// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// One authentication method of a local SOCKS5 endpoint.
/// </summary>
/// <remarks>
/// <para>
/// A consumer adds one to require a method of its own, or to check names and passwords another way. An instance is
/// shared and safe to call from several threads at once. A method of its own that checks a secret should answer a
/// refusal late by itself, as <see cref="SshSocks5PasswordAuthenticator"/> does.
/// </para>
/// <para>
/// Specification: RFC 1928 section 3.
/// </para>
/// </remarks>
public interface ISshSocks5Authenticator
{
	/// <summary>Gets the number of the method.</summary>
	/// <value>2 for user name and password; 0x80 to 0xFE for a method of a consumer's own.</value>
	byte Method { get; }

	/// <summary>Runs the method, after the endpoint has chosen it for a client.</summary>
	/// <param name="stream">The connection of the client. The method reads and writes its own messages on it.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is also cancelled when the
	/// handshake time runs out.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to serve the client's request, and
	/// <see langword="false"/> to close the connection, after the method has sent what says so.
	/// </returns>
	ValueTask<bool> AuthenticateAsync(Stream stream, CancellationToken cancellationToken = default);
}
