// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A host key that signs with a constant and records what it was asked to sign.</summary>
internal sealed class ToySigner(string algorithm, string identity = "first") : ISshSigner
{
	public SshPublicKey PublicKey { get; } = new() { KeyType = algorithm, Blob = Blob(algorithm, identity) };

	public IReadOnlyList<string> Algorithms { get; } = [algorithm];

	public ConcurrentQueue<byte[]> Signed { get; } = new();

	public static byte[] Blob(string algorithm, string identity) => new PeerDataWriter().WriteString(algorithm).WriteString(identity).ToArray();

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		Signed.Enqueue(data.ToArray());

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(new PeerDataWriter().WriteString(algorithm).WriteString("signature").ToArray());
	}
}
