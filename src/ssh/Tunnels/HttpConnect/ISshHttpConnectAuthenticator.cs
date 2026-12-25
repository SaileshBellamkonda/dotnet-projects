// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>
/// The proxy authentication of a local HTTP CONNECT endpoint.
/// </summary>
/// <remarks>
/// <para>
/// A consumer replaces <c>Basic</c> with a scheme of its own, or checks names and passwords another way. An instance is
/// shared and safe to call from several threads at once.
/// </para>
/// <para>
/// The endpoint answers credentials that are refused one second late, whichever the authenticator, so it need not wait
/// itself.
/// </para>
/// <para>
/// Specification: RFC 9110 section 11.7.
/// </para>
/// </remarks>
public interface ISshHttpConnectAuthenticator
{
	/// <summary>Gets what the endpoint asks for when it refuses a request.</summary>
	/// <value>The value of <c>Proxy-Authenticate</c>, on one line of printable US-ASCII.</value>
	string Challenge { get; }

	/// <summary>Judges the credentials of a request.</summary>
	/// <param name="authorization">The value of <c>Proxy-Authorization</c>; <see langword="null"/> when the request has none.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is also cancelled when the
	/// handshake time runs out.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to serve the request.</returns>
	ValueTask<bool> AuthenticateAsync(string? authorization, CancellationToken cancellationToken = default);
}
