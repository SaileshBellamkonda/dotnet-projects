// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// The cipher and MAC <c>none</c> of a test: packets travel as they are, without a tag. Both ends of a test add them to
/// make a transport that does not protect.
/// </summary>
internal sealed class PlainCipher(string name = PlainCipher.NAME) : ISshCipherAlgorithm
{
	public const string NAME = "none";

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

	/// <summary>Adds the cipher <c>none</c> and puts it first.</summary>
	public static void WithoutConfidentiality(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddCipher(ServerHost.OWNER, new PlainCipher())
		.UpdateAlgorithmOrder(ServerHost.OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == NAME)]);

	/// <summary>Puts a CTR cipher first, with the MAC <c>none</c>: encrypted, but a change is not detected.</summary>
	public static void WithoutIntegrity(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddMac(ServerHost.OWNER, new NoneMac())
		.UpdateAlgorithmOrder(ServerHost.OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == "aes256-ctr")])
		.UpdateAlgorithmOrder(ServerHost.OWNER, SshAlgorithmCategory.Mac, static names => [.. names.OrderByDescending(static name => name == NAME)]);

	/// <summary>
	/// As <see cref="WithoutIntegrity"/>, with a cipher that only counts as encryption, for where no CTR cipher exists.
	/// </summary>
	public static void EncryptedWithoutIntegrity(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddCipher(ServerHost.OWNER, new PlainCipher("clear@example.com"))
		.AddMac(ServerHost.OWNER, new NoneMac())
		.UpdateAlgorithmOrder(ServerHost.OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == "clear@example.com")])
		.UpdateAlgorithmOrder(ServerHost.OWNER, SshAlgorithmCategory.Mac, static names => [.. names.OrderByDescending(static name => name == NAME)]);

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Transform();

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Transform();

	private sealed class Transform : ISshPacketEncryptor, ISshPacketDecryptor
	{
		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
		}

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) =>
			throw new InvalidOperationException("The length of this cipher travels in clear.");

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag) => true;

		public void Dispose()
		{
		}
	}

	private sealed class NoneMac : ISshMacAlgorithm
	{
		public string Name => NAME;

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
}
