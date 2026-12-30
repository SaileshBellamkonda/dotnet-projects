// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.BouncyCastle;
using GoldBull.Ssh.BouncyCastleAlgorithms;
using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Keys;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Interop.Peers;

/// <summary>
/// The algorithms the two ends of these tests register beside the built-in ones: the legacy package, the BouncyCastle package, the
/// sample cipher and delayed compression.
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
			.AddBouncyCastleAlgorithms(OWNER)
			.AddBouncyCastleSha1KeyExchanges(OWNER)
			.AddChaCha20Poly1305()
			.AddCompression(OWNER, SshZlibCompression.Delayed);

	/// <summary>Makes an RSA key of the legacy package's key type, which signs as <c>ssh-rsa</c> too.</summary>
	/// <returns>The key.</returns>
	public static ISshPrivateKey NewRsaKey()
	{
		using ISshPrivateKey key = new SshRsaKeyType().Generate(3072);
		byte[] info = key.ExportPkcs8PrivateKey().ToArray();

		return Ask("ssh-rsa", keyType => keyType.ImportPkcs8PrivateKey(info)!);
	}

	/// <summary>Makes an Ed25519 key with the key type of the BouncyCastle package.</summary>
	/// <returns>The key.</returns>
	public static ISshPrivateKey NewEd25519Key()
	{
		// An Ed25519 private key in PKCS#8 is a fixed prefix and the 32 random bytes (RFC 8410 sections 3 and 7).
		byte[] info = [.. Convert.FromHexString("302E020100300506032B657004220420"), .. RandomNumberGenerator.GetBytes(32)];

		return Ask("ssh-ed25519", keyType => keyType.ImportPkcs8PrivateKey(info)!);
	}

	// Takes a key type from a registry, as a consumer would take one that another package registered.
	private static ISshPrivateKey Ask(string name, Func<ISshKeyType, ISshPrivateKey> make)
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureAlgorithms(AddAll);
		using ServiceProvider provider = services.BuildServiceProvider();

		return make(provider.GetRequiredService<ISshRegistry>().KeyTypes.Single(keyType => keyType.Name == name));
	}

	/// <summary>Makes a registry with all the algorithms, for what takes one outside a client or a server.</summary>
	/// <returns>The provider that owns the registry.</returns>
	public static ServiceProvider BuildRegistry()
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureAlgorithms(AddAll);

		return services.BuildServiceProvider();
	}

	/// <summary>Puts one name ahead of the others of its category, so that a peer that has it gets it (RFC 4253 section 7.1).</summary>
	/// <param name="scope">The algorithms of a client or a server.</param>
	/// <param name="category">The category.</param>
	/// <param name="name">The name to offer first.</param>
	public static void Prefer(ISshAlgorithmsBuilder scope, SshAlgorithmCategory category, string name) =>
		scope.UpdateAlgorithmOrder(OWNER, category, _ => [name]);
}
