// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A known host store as a consumer would supply one; it holds nothing.</summary>
internal sealed class FakeKnownHostStore : ISshKnownHostStore
{
	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) => ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([]);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
}
