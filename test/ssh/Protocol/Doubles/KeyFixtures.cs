// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>Keys and public key files made without the library under test (RFC 4253 section 6.6; RFC 4716 section 3).</summary>
internal static class KeyFixtures
{
	public const string BEGIN = "---- BEGIN SSH2 PUBLIC KEY ----";
	public const string END = "---- END SSH2 PUBLIC KEY ----";

	/// <summary>Removes a folder a test made: each of its files by name, then the folder, which is then empty.</summary>
	public static void Discard(DirectoryInfo folder)
	{
		foreach (FileInfo file in folder.GetFiles())
		{
			file.Delete();
		}

		folder.Delete();
	}

	/// <summary>Writes a store file as its owner would: others cannot write it, whatever the umask is.</summary>
	public static Task WriteStoreAsync(string path, string content, CancellationToken cancellationToken) =>
		WriteStoreAsync(path, Encoding.UTF8.GetBytes(content), cancellationToken);

	/// <summary>Writes a store file from its bytes.</summary>
	public static async Task WriteStoreAsync(string path, byte[] content, CancellationToken cancellationToken)
	{
		await System.IO.File.WriteAllBytesAsync(path, content, cancellationToken);

		if (!OperatingSystem.IsWindows())
		{
			System.IO.File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
	}

	/// <summary>Gets a registry that knows the key types of the library.</summary>
	public static TestRegistry Registry()
	{
		TestRegistry registry = TestRegistry.Default();
		registry.KeyTypes.Add(new SshRsaKeyType());
		registry.KeyTypes.Add(SshEcdsaKeyType.NistP256);
		registry.KeyTypes.Add(SshEcdsaKeyType.NistP384);
		registry.KeyTypes.Add(SshEcdsaKeyType.NistP521);

		return registry;
	}

	public static byte[] EcdsaBlob(ECDsa key)
	{
		ECParameters parameters = key.ExportParameters(includePrivateParameters: false);
		string curve = $"nistp{key.KeySize}";

		return new PeerDataWriter()
			.WriteString($"ecdsa-sha2-{curve}")
			.WriteString(curve)
			.WriteString((byte[])[4, .. parameters.Q.X!, .. parameters.Q.Y!])
			.ToArray();
	}

	public static byte[] RsaBlob(RSA key)
	{
		RSAParameters parameters = key.ExportParameters(includePrivateParameters: false);

		return RsaHostKey.Encode(
			new BigInteger(parameters.Exponent, isUnsigned: true, isBigEndian: true),
			new BigInteger(parameters.Modulus, isUnsigned: true, isBigEndian: true));
	}

	/// <summary>Gets a new nistp256 public key.</summary>
	public static SshPublicKey PublicKey()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

		return new SshPublicKey { KeyType = "ecdsa-sha2-nistp256", Blob = EcdsaBlob(key) };
	}

	/// <summary>Gets a public key file with the given header lines and the body in lines of 70 characters.</summary>
	public static string File(ReadOnlySpan<byte> blob, params string[] headers) =>
		string.Join('\n', [BEGIN, .. headers, .. Convert.ToBase64String(blob).Chunk(70).Select(static line => new string(line)), END, string.Empty]);
}
