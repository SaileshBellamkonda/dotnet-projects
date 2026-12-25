// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>An authorized key store as a consumer would supply one; it holds nothing.</summary>
internal sealed class FakeAuthorizedKeyStore : ISshAuthorizedKeyStore
{
	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) => ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>([]);

	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
}
