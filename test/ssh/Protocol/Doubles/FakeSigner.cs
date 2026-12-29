// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A signer as a consumer would supply one; it signs nothing.</summary>
internal sealed class FakeSigner : ISshSigner
{
	public SshPublicKey PublicKey { get; } = new() { KeyType = "key@example.com", Blob = new byte[] { 1 } };

	public IReadOnlyList<string> Algorithms { get; } = ["key@example.com"];

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");
}
