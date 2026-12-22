// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// One GSS-API security context, built from the tokens both sides exchange.
/// </summary>
/// <remarks>
/// <para>
/// A context belongs to one exchange and is used by one caller at a time. Disposing it discards the keys it holds.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 2.1 and 3.4 to 3.6.
/// </para>
/// </remarks>
public interface ISshGssContext : IDisposable
{
	/// <summary>Gets a value that indicates whether the context is established.</summary>
	/// <value><see langword="true"/> after the last step of this side.</value>
	bool IsCompleted { get; }

	/// <summary>Gets a value that indicates whether the established context protects integrity.</summary>
	/// <value>
	/// <see langword="true"/> when integrity codes can be made and checked. It means nothing before
	/// <see cref="IsCompleted"/>.
	/// </value>
	bool HasIntegrity { get; }

	/// <summary>Gets a value that indicates whether the peer of the established context was authenticated.</summary>
	/// <value>
	/// <see langword="true"/> when both sides are authenticated. It means nothing before <see cref="IsCompleted"/>.
	/// </value>
	bool HasMutualAuthentication { get; }

	/// <summary>Gets the name of the peer.</summary>
	/// <value>
	/// The principal, for example <c>alice@EXAMPLE.COM</c>; <see langword="null"/> before the context is established or
	/// when the mechanism gives none.
	/// </value>
	string? PeerName { get; }

	/// <summary>Processes a token of the peer and makes the next one.</summary>
	/// <param name="inputToken">The token of the peer; empty for the first step of a client. Untrusted.</param>
	/// <returns>
	/// The token to send, if any, and the error when the step failed. A failed step can still have a token, which tells
	/// the peer what went wrong.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when the context is established already or has failed.</exception>
	SshGssStep ProcessToken(ReadOnlySpan<byte> inputToken);

	/// <summary>Makes a message integrity code.</summary>
	/// <param name="data">The bytes to cover.</param>
	/// <returns>The integrity code.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the context is not established or protects no integrity.
	/// </exception>
	byte[] ComputeIntegrityCode(ReadOnlySpan<byte> data);

	/// <summary>Checks a message integrity code of the peer.</summary>
	/// <param name="data">The bytes the code covers.</param>
	/// <param name="integrityCode">The code. Untrusted.</param>
	/// <returns><see langword="true"/> when the peer made the code over these bytes.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the context is not established or protects no integrity.
	/// </exception>
	bool VerifyIntegrityCode(ReadOnlySpan<byte> data, ReadOnlySpan<byte> integrityCode);
}
