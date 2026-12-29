// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>
/// A cipher of a consumer that leaves packets as they are: <c>none</c>, or a private name. It records the lengths of
/// the keys it is given and can be told to fail.
/// </summary>
internal sealed class PlainCipher(string name) : ISshCipherAlgorithm
{
	public string Name => name;

	public int KeyLength => 24;

	public int IvLength => 12;

	public int BlockSize => 8;

	public SshCipherMacMode MacMode => SshCipherMacMode.Separate;

	public int TagLength => 0;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	public bool AlignsLengthField => true;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange => false;

	public Exception? Failure { get; init; }

	/// <summary>Gets the key and IV length of every transform that was made.</summary>
	public ConcurrentQueue<(int Key, int Iv)> Created { get; } = new();

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		Created.Enqueue((key.Length, iv.Length));

		return new Transform(Failure);
	}

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		Created.Enqueue((key.Length, iv.Length));

		return new Transform(Failure);
	}

	private sealed class Transform(Exception? failure) : ISshPacketEncryptor, ISshPacketDecryptor
	{
		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
			if (failure is not null)
			{
				throw failure;
			}
		}

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) => throw new InvalidOperationException("The length of this cipher travels in clear.");

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag) => true;

		public void Dispose()
		{
		}
	}
}

/// <summary>The MAC <c>none</c> of a consumer: no tag.</summary>
internal sealed class NoneMac : ISshMacAlgorithm
{
	public string Name => "none";

	public int KeyLength => 0;

	public int TagLength => 0;

	public bool EncryptThenMac => false;

	public ISshMac Create(ReadOnlySpan<byte> key) => new Instance();

	private sealed class Instance : ISshMac
	{
		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
		}

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag) => true;

		public void Dispose()
		{
		}
	}
}

/// <summary>
/// ECDH that says the server is proven by the use of the new keys, so that the client does not read its signature. The
/// server side is the real one.
/// </summary>
internal sealed class UnsignedProofKeyExchange : ISshKeyExchangeAlgorithm
{
	public const string NAME = "implicit@goldbull.test";

	private static readonly SshEcdhKeyExchange Inner = SshEcdhKeyExchange.NistP256;

	public string Name => NAME;

	public ISshHash Hash => Inner.Hash;

	public SshSharedSecretEncoding SharedSecretEncoding => Inner.SharedSecretEncoding;

	public SshServerProof ServerProof => SshServerProof.Implicit;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => Inner.RequiredHostKeyCapabilities;

	public int SecurityStrength => Inner.SecurityStrength;

	public IReadOnlyList<SshMessageDeclaration> Messages => Inner.Messages;

	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		Inner.RunClientAsync(context, cancellationToken);

	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		Inner.RunServerAsync(context, cancellationToken);
}
