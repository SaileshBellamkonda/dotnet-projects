// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The keys of the logged-in user, as the publickey subsystem lists and changes them.</summary>
/// <remarks>
/// <para>
/// No operation names a user: it is the one of the login record.
/// </para>
/// <para>
/// Specification: RFC 4819 sections 4.1 to 4.3.
/// </para>
/// </remarks>
internal interface ISshServerKeyAuthority
{
	/// <summary>Gets the keys of the user.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the keys.</returns>
	ValueTask<IReadOnlyList<SshAuthorizedKey>> ListKeysAsync(CancellationToken cancellationToken = default);

	/// <summary>Adds a key for the user.</summary>
	/// <param name="key">The key with its restrictions.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the key is stored.</returns>
	ValueTask AddKeyAsync(SshAuthorizedKey key, CancellationToken cancellationToken = default);

	/// <summary>Removes a key of the user.</summary>
	/// <param name="publicKey">The key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns whether there was such a key.</returns>
	ValueTask<bool> RemoveKeyAsync(SshPublicKey publicKey, CancellationToken cancellationToken = default);
}
