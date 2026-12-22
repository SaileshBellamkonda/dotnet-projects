// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// What a key exchange method returns.
/// </summary>
/// <remarks>
/// <para>
/// Returning the result hands its buffers to the libraries: the method keeps no reference to them and does not change
/// them.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7.2 and 8.
/// </para>
/// </remarks>
public sealed class SshKeyExchangeResult
{
	/// <summary>Gets the raw shared secret, before encoding.</summary>
	/// <value>A buffer of its own, which the libraries zero once the keys are derived.</value>
	public required Memory<byte> SharedSecret { get; init; }

	/// <summary>Gets the exchange hash.</summary>
	/// <value>As long as a digest of the method's hash.</value>
	public required ReadOnlyMemory<byte> ExchangeHash { get; init; }

	/// <summary>Gets the public host key blob the server sent.</summary>
	/// <value>Set by the client side. Empty when the server sent none, and on the server side.</value>
	public ReadOnlyMemory<byte> HostKeyBlob { get; init; }

	/// <summary>Gets the server's signature over the exchange hash.</summary>
	/// <value>
	/// Set by the client side of a method with <see cref="SshServerProof.HostSignature"/>. Empty otherwise.
	/// </value>
	public ReadOnlyMemory<byte> HostKeySignature { get; init; }

	/// <summary>Gets what the method keeps for a later authentication, such as a GSS-API context.</summary>
	/// <value>
	/// <see langword="null"/> for a method that keeps nothing. Returning it hands it to the libraries: they keep that of
	/// the first key exchange for the life of the connection and dispose it when the connection ends, and dispose that
	/// of a later exchange at once.
	/// </value>
	public IDisposable? KeyExchangeState { get; init; }
}
