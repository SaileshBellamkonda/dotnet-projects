// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// A key exchange method.
/// </summary>
/// <remarks>
/// <para>
/// A method runs as ordinary sequential code: it sends and receives its messages through the context and returns the
/// result. Either side can send first, and there can be any number of round trips, so Diffie-Hellman, group exchange,
/// elliptic curve, KEM, hybrid and token based methods all fit. The libraries do the rest: negotiation, the guessed
/// packet, NEWKEYS, host key trust, signature verification and key derivation.
/// </para>
/// <para>
/// One instance serves many connections at once. Everything that belongs to one run, ephemeral keys and secrets
/// included, is held in locals of the run and disposed or zeroed on every way out of it, failures and cancellation
/// too.
/// </para>
/// <para>
/// A method rejects bad input by throwing <see cref="SshException"/>. Its
/// <see cref="SshException.DisconnectReason"/> chooses the code sent to the peer; without one, and for any other
/// exception, the code is <see cref="SshDisconnectReason.KeyExchangeFailed"/>.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7 and 8.
/// </para>
/// </remarks>
public interface ISshKeyExchangeAlgorithm : ISshAlgorithm
{
	/// <summary>Gets the hash of the method.</summary>
	/// <value>Used for the exchange hash and for key derivation.</value>
	ISshHash Hash { get; }

	/// <summary>Gets the encoding of the shared secret.</summary>
	/// <value>How the libraries encode the secret the method returns.</value>
	SshSharedSecretEncoding SharedSecretEncoding { get; }

	/// <summary>Gets how the method proves the server.</summary>
	/// <value>What the libraries check after the method returns on the client.</value>
	SshServerProof ServerProof { get; }

	/// <summary>Gets what the method needs of the host key algorithm.</summary>
	/// <value>
	/// A negotiated host key algorithm has all of the capabilities named. At least one, or none for a method whose
	/// <see cref="ServerProof"/> is <see cref="SshServerProof.Method"/> and that needs no host key at all; only such a
	/// method also runs with the <c>null</c> host key algorithm of RFC 4462 section 5.
	/// </value>
	SshHostKeyCapabilities RequiredHostKeyCapabilities { get; }

	/// <summary>Gets the security strength of the method.</summary>
	/// <value>
	/// In bits. Default preference lists put stronger methods first, and hold none below 112 bits.
	/// </value>
	/// <remarks>
	/// Specification: RFC 4251 section 9.3.8; RFC 9142 section 3.
	/// </remarks>
	int SecurityStrength { get; }

	/// <summary>Gets the messages the method sends and accepts.</summary>
	/// <value>Each number is from 30 to 49. The list does not change.</value>
	/// <remarks>
	/// Specification: RFC 4251 section 7.
	/// </remarks>
	IReadOnlyList<SshMessageDeclaration> Messages { get; }

	/// <summary>Runs the client side of the method.</summary>
	/// <param name="context">The connection's side of the exchange. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result of the exchange.</returns>
	/// <exception cref="SshException">Thrown when the method rejects the exchange.</exception>
	ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default);

	/// <summary>Runs the server side of the method.</summary>
	/// <param name="context">The connection's side of the exchange. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result of the exchange.</returns>
	/// <exception cref="SshException">Thrown when the method rejects the exchange.</exception>
	ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default);
}
