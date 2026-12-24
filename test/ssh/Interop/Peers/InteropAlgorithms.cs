// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.BouncyCastleAlgorithms;
using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Keys;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Interop.Peers;

/// <summary>
/// The algorithms the two ends of these tests register beside the built-in ones: the legacy package, the sample built on
/// BouncyCastle and delayed compression.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class InteropAlgorithms
{
	/// <summary>The owner these tests register under.</summary>
	public const string OWNER = "GoldBull.Ssh.Interop";

	/// <summary>Registers the algorithms. They are offered after the built-in ones.</summary>
	/// <param name="scope">The algorithms of a client or a server.</param>
	public static void AddAll(ISshAlgorithmsBuilder scope) =>
		scope
			.AddLegacyAlgorithms(OWNER)
			.AddBouncyCastleAlgorithms()
			.AddCompression(OWNER, SshZlibCompression.Delayed)
			.AddCipher(OWNER, new PrivateName(SampleChaCha20Poly1305()));

	/// <summary>Makes an RSA key of the legacy package's key type, which signs as <c>ssh-rsa</c> too.</summary>
	/// <returns>The key.</returns>
	public static ISshPrivateKey NewRsaKey()
	{
		using ISshPrivateKey key = new SshRsaKeyType().Generate(3072);
		byte[] info = key.ExportPkcs8PrivateKey().ToArray();

		return Ask("ssh-rsa", keyType => keyType.ImportPkcs8PrivateKey(info)!);
	}

	/// <summary>Makes an Ed25519 key with the sample's key type.</summary>
	/// <returns>The key.</returns>
	public static ISshPrivateKey NewEd25519Key()
	{
		// An Ed25519 private key in PKCS#8 is a fixed prefix and the 32 random bytes (RFC 8410 sections 3 and 7).
		byte[] info = [.. Convert.FromHexString("302E020100300506032B657004220420"), .. RandomNumberGenerator.GetBytes(32)];

		return Ask("ssh-ed25519", keyType => keyType.ImportPkcs8PrivateKey(info)!);
	}

	private static ISshCipherAlgorithm SampleChaCha20Poly1305()
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureAlgorithms(static scope => scope.AddChaCha20Poly1305());
		using ServiceProvider provider = services.BuildServiceProvider();

		return provider.GetRequiredService<ISshRegistry>().Ciphers.Single(static cipher => cipher.Name == "chacha20-poly1305");
	}

	// Takes a key type from a registry, as a consumer would take one that another package registered.
	private static ISshPrivateKey Ask(string name, Func<ISshKeyType, ISshPrivateKey> make)
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureAlgorithms(AddAll);
		using ServiceProvider provider = services.BuildServiceProvider();

		return make(provider.GetRequiredService<ISshRegistry>().KeyTypes.Single(keyType => keyType.Name == name));
	}

	// The sample's cipher under its deployed name, chacha20-poly1305@openssh.com, which the draft calls identical to the
	// registered chacha20-poly1305 (draft-ietf-sshm-chacha20-poly1305-04 section 1). The sample registers the registered
	// name alone (section 11), and the peer has the deployed one.
	private sealed class PrivateName(ISshCipherAlgorithm cipher) : ISshCipherAlgorithm
	{
		public string Name => "chacha20-poly1305@openssh.com";

		public int KeyLength => cipher.KeyLength;

		public int IvLength => cipher.IvLength;

		public int BlockSize => cipher.BlockSize;

		public SshCipherMacMode MacMode => cipher.MacMode;

		public int TagLength => cipher.TagLength;

		public SshPacketLengthEncoding LengthEncoding => cipher.LengthEncoding;

		public bool AlignsLengthField => cipher.AlignsLengthField;

		public bool ExposesNextIv => cipher.ExposesNextIv;

		public bool RequiresStrictKeyExchange => cipher.RequiresStrictKeyExchange;

		public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => cipher.CreateEncryptor(key, iv);

		public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => cipher.CreateDecryptor(key, iv);
	}

	/// <summary>Puts one name ahead of the others of its category, so that a peer that has it gets it (RFC 4253 section 7.1).</summary>
	/// <param name="scope">The algorithms of a client or a server.</param>
	/// <param name="category">The category.</param>
	/// <param name="name">The name to offer first.</param>
	public static void Prefer(ISshAlgorithmsBuilder scope, SshAlgorithmCategory category, string name) =>
		scope.UpdateAlgorithmOrder(OWNER, category, _ => [name]);
}
