// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>
/// The <c>Basic</c> scheme, with a check that the caller gives.
/// </summary>
/// <remarks>
/// <para>
/// The scheme sends the password in a form that anyone who reads the connection can decode.
/// </para>
/// <para>
/// Specification: RFC 7617 section 2.
/// </para>
/// </remarks>
public sealed class SshHttpConnectBasicAuthenticator : ISshHttpConnectAuthenticator
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshHttpConnectBasicAuthenticator"/> class.
	/// </summary>
	/// <param name="realm">The realm the challenge names.</param>
	/// <param name="verify">Says whether a user name and password are right.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, or the realm holds a control character.
	/// </exception>
	public SshHttpConnectBasicAuthenticator(string realm, Func<string, ReadOnlyMemory<char>, CancellationToken, ValueTask<bool>> verify) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Challenge => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<bool> AuthenticateAsync(string? authorization, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
