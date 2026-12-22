// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// The user name and password method, with a check that the caller gives.
/// </summary>
/// <remarks>
/// <para>
/// The method sends the password in clear text between the SOCKS client and this endpoint.
/// </para>
/// <para>
/// Specification: RFC 1929 sections 2 and 3.
/// </para>
/// </remarks>
public sealed class SshSocks5PasswordAuthenticator : ISshSocks5Authenticator
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshSocks5PasswordAuthenticator"/> class.
	/// </summary>
	/// <param name="verify">Says whether a user name and password are right.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="verify"/> is <see langword="null"/>.</exception>
	public SshSocks5PasswordAuthenticator(Func<string, ReadOnlyMemory<char>, CancellationToken, ValueTask<bool>> verify) => throw new NotImplementedException();

	/// <inheritdoc/>
	public byte Method => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<bool> AuthenticateAsync(Stream stream, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
