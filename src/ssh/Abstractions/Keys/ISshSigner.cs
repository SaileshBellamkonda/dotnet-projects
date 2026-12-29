// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// Signs with a private key that stays where it is.
/// </summary>
/// <remarks>
/// <para>
/// The key can be in a file that was read, in an agent, in a certificate store, in a hardware module or behind a
/// service of the consumer's own. The contract has no way to get the private key out, and needs no .NET key object.
/// </para>
/// <para>
/// An instance is safe to call from several threads at once; one that can do only one thing at a time queues the
/// calls itself. A signer that holds handles or connections implements <see cref="IDisposable"/> or
/// <see cref="IAsyncDisposable"/>, and whoever created it disposes it.
/// </para>
/// <para>
/// Specification: RFC 4252 section 7; RFC 4253 sections 6.6 and 8.
/// </para>
/// </remarks>
public interface ISshSigner
{
	/// <summary>Gets the public key of the pair.</summary>
	/// <value>It does not change.</value>
	SshPublicKey PublicKey { get; }

	/// <summary>Gets the signature algorithms the key can sign with.</summary>
	/// <value>Algorithm names, the preferred one first. The list does not change and is not empty.</value>
	IReadOnlyList<string> Algorithms { get; }

	/// <summary>Signs data.</summary>
	/// <param name="algorithm">One of <see cref="Algorithms"/>.</param>
	/// <param name="data">
	/// The data to sign; the algorithm applies its own hash. It is read before the returned task completes and not kept.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the whole signature blob as it travels, algorithm name included.
	/// The caller owns it.
	/// </returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.AlgorithmNotSupported"/> for any other algorithm, before the key is used,
	/// and with the failure that applies when signing fails.
	/// </exception>
	ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
}
