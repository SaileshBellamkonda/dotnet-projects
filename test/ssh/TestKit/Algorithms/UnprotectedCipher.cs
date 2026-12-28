// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.TestKit.Algorithms;

/// <summary>
/// The cipher and MAC <c>none</c> of a test: packets travel as they are, without a tag. Both ends of a test add them to
/// make a transport that does not protect.
/// </summary>
/// <param name="name">The name the cipher has.</param>
public sealed class UnprotectedCipher(string name = UnprotectedCipher.NONE) : ISshCipherAlgorithm
{
	/// <summary>The name of the cipher and of the MAC.</summary>
	public const string NONE = "none";
	private const string OWNER = "tests";

	/// <inheritdoc />
	public string Name => name;

	/// <inheritdoc />
	public int KeyLength => 24;

	/// <inheritdoc />
	public int IvLength => 12;

	/// <inheritdoc />
	public int BlockSize => 8;

	/// <inheritdoc />
	public SshCipherMacMode MacMode => SshCipherMacMode.Separate;

	/// <inheritdoc />
	public int TagLength => 0;

	/// <inheritdoc />
	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	/// <inheritdoc />
	public bool AlignsLengthField => true;

	/// <inheritdoc />
	public bool ExposesNextIv => false;

	/// <inheritdoc />
	public bool RequiresStrictKeyExchange => false;

	/// <summary>Adds the cipher <c>none</c> and puts it first.</summary>
	/// <param name="algorithms">The algorithms of one end.</param>
	public static void WithoutConfidentiality(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddCipher(OWNER, new UnprotectedCipher())
		.UpdateAlgorithmOrder(OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == NONE)]);

	/// <summary>Puts a CTR cipher first, with the MAC <c>none</c>: encrypted, but a change is not detected.</summary>
	/// <param name="algorithms">The algorithms of one end.</param>
	public static void WithoutIntegrity(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddMac(OWNER, new NoneMac())
		.UpdateAlgorithmOrder(OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == "aes256-ctr")])
		.UpdateAlgorithmOrder(OWNER, SshAlgorithmCategory.Mac, static names => [.. names.OrderByDescending(static name => name == NONE)]);

	/// <summary>
	/// As <see cref="WithoutIntegrity"/>, with a cipher that only counts as encryption, for where no CTR cipher exists.
	/// </summary>
	/// <param name="algorithms">The algorithms of one end.</param>
	public static void EncryptedWithoutIntegrity(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddCipher(OWNER, new UnprotectedCipher("clear@example.com"))
		.AddMac(OWNER, new NoneMac())
		.UpdateAlgorithmOrder(OWNER, SshAlgorithmCategory.Cipher, static names => [.. names.OrderByDescending(static name => name == "clear@example.com")])
		.UpdateAlgorithmOrder(OWNER, SshAlgorithmCategory.Mac, static names => [.. names.OrderByDescending(static name => name == NONE)]);

	/// <inheritdoc />
	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Transform();

	/// <inheritdoc />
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
		public string Name => NONE;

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
