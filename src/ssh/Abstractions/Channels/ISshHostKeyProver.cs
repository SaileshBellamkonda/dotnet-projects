// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Channels;

/// <summary>Proves that a server holds host keys, without giving out what signs with them.</summary>
/// <remarks>
/// <para>
/// The data is built by the implementation from its own session identifier, so a caller cannot have bytes of its own
/// signed.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-hostkey-update-02 sections 2.2 and 2.2.1.
/// </para>
/// </remarks>
[Experimental("GBSSH007", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/host-key-rotation.html")]
public interface ISshHostKeyProver
{
	/// <summary>Signs one proof with each of the keys asked for.</summary>
	/// <param name="form">The names the proof is made under.</param>
	/// <param name="keys">The public key blobs, each a plain host key of the connection, named once.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns one signature for each key, in the order asked, or
	/// <see langword="null"/> when a key is not one that can be proved; nothing is signed then. What a signer throws is
	/// passed on.
	/// </returns>
	ValueTask<IReadOnlyList<ReadOnlyMemory<byte>>?> ProveAsync(
		SshHostKeyProofForm form,
		IReadOnlyList<ReadOnlyMemory<byte>> keys,
		CancellationToken cancellationToken = default);
}
