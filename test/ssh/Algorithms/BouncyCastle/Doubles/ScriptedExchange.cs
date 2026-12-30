// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

/// <summary>
/// The connection of one run of a key exchange method, on either side: it plays the given messages of the peer and keeps
/// what the method sends and hashes.
/// </summary>
internal sealed class ScriptedExchange(ISshRandom random, params SshMessage[] incoming) : ISshClientKeyExchangeContext, ISshServerKeyExchangeContext
{
	public static readonly byte[] HostKey = [1, 2, 3, 4];

	public static readonly byte[] Signature = [5, 6, 7];

	private readonly Queue<SshMessage> _incoming = new(incoming);

	public List<SshMessage> Sent { get; } = [];

	public byte[] HashedFields { get; private set; } = [];

	public byte[] HashedSecret { get; private set; } = [];

	public string HostName => "server.example.test";

	public string HostKeyAlgorithm => "ssh-ed25519";

	public ReadOnlyMemory<byte> HostKeyBlob => HostKey;

	public ISshRandom Random => random;

	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		Sent.Add(new SshMessage(message.Number, message.Body.ToArray()));
		return ValueTask.CompletedTask;
	}

	public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) =>
		_incoming.TryDequeue(out SshMessage message)
			? ValueTask.FromResult(message)
			: throw new InvalidOperationException("The method asked for more messages than the test gave.");

	public void ComputeExchangeHash(ReadOnlySpan<byte> methodFields, ReadOnlySpan<byte> sharedSecret, Span<byte> destination)
	{
		HashedFields = methodFields.ToArray();
		HashedSecret = sharedSecret.ToArray();
		destination.Fill(9);
	}

	public ValueTask<ReadOnlyMemory<byte>> SignExchangeHashAsync(ReadOnlyMemory<byte> exchangeHash, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ReadOnlyMemory<byte>>(Signature);
}
