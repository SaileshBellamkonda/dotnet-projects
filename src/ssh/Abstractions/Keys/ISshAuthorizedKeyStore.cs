// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// Keeps the public keys each user may log in with.
/// </summary>
/// <remarks>
/// <para>
/// A call concerns one user and never returns or changes the keys of another. An implementation is safe to call from
/// several threads at once, and fails with <see cref="SshKeyException"/> when it cannot read the user's keys
/// completely.
/// </para>
/// <para>
/// Specification: RFC 4819 section 4.
/// </para>
/// </remarks>
public interface ISshAuthorizedKeyStore
{
	/// <summary>Gets the keys of a user.</summary>
	/// <param name="userName">The user name, which comes from the peer and is untrusted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the keys, empty for a user without any or unknown.</returns>
	ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default);

	/// <summary>Adds a key for a user, or replaces the options of one the user has.</summary>
	/// <param name="userName">The user name.</param>
	/// <param name="key">The key and its options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the key is stored.</returns>
	ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default);

	/// <summary>Removes a key of a user.</summary>
	/// <param name="userName">The user name.</param>
	/// <param name="publicKey">The key to remove.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the user had the key.</returns>
	ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default);
}
