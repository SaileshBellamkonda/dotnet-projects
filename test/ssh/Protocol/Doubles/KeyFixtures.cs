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

	/// <summary>
	/// A throwaway RSA private key, PKCS #8 in base64, made for the tests with a 2054-bit modulus: a length that is not a
	/// whole number of bytes, which the platform does not generate by itself.
	/// </summary>
	public const string RSA_2054_PKCS8 =
		"MIIEwAIBADANBgkqhkiG9w0BAQEFAASCBKowggSmAgEAAoIBAS45+awwVl/s6Yybs6JtPFZiRsI3Ej3oEzDMZ5rfEcauz0tfcPfJ" +
		"T4HnqHAnqNCcmMVqxRwz3uEq3OOgRYRAygo8BMPs5NHqZlg0HohdLYNqTFhTuwvK/BSQgfBrWjz/1mQfkJlWmWyBpzU97rqeqEwi" +
		"71qbWrZbIWZsXnE4I+045Wzf4ahfMLfCSNxNx9WhKuP5JVn8s9XRGro3clXadpRPoy6NWcrZMeAkDdMh0YPgQB0bwr5MBHsSFlp9" +
		"730CtEf2P+QWaGA67hQ8YxNsowYPNB+X0mc8dz/Mytp9HdmcqWaM3QP6NSWs2ttjkgqXHp/frQV8pI9vpmMVTElvSCgLAgMBAAEC" +
		"ggEBCbf5pHhzKG7EOWIg1bTWmyjFTJ7McISCyF8pJxfgAmANSAD0XLwPwbWFJbNI3DcYLWVBtKi5Iqji0N6IzwHaGGW+8Lw07Wc1" +
		"BjVK+Aty/q6SB33vFM8jyWUKVJQVYD6/gcRbH8njrrrhfyGat9SUeJFdtjR0UWN+dayx/Ga7suug/GbgXsnFszQN6t3uGxJvPXyb" +
		"OJ6eyLw2EZkQE9AtE1KImNc8vIGJ61dZ8G0YMIDSNqccRrFolThPXaB2iJMLiHP4UPtP7JyEwcmLjGxXntONfNqyYJxEFtm1edPo" +
		"SZdmRl28KqHLXou1h8R1tmSS/XKxWyKoonGBo1d3NSrjIbUCgYEHk0xO4NKlNp5fLR8ywhDByjPDC5Nb11a1K60IxbyBcWHaQklN" +
		"c/OTfjZzxzYJmnB/uRwZgslouJ5V9TWWTGuhMGiR7UIUYnW8Zfe07HYhUbMuXT5222/Tv1feW3syjFnGTjXSGsIYCiJArpC4dhVq" +
		"P/op9ugxdgCH5g5FIj6ErO0CgYEGGil1tWJ9dWvLmvOXplCch9lhk9Ze+5ILAMZ8iPyslTXbXZYYN3R9CyWRWvx2mvvR1AANdHG0" +
		"gVw6ZBP/SDZ1UqCgNPK55vb9cpWzMnmdARS8WkWHXq0MrdwjGeFpcHA7txWkPgIcowN9TX8E0VcoyP0yA/+ctOWXQlKzt/YmAdcC" +
		"gYEHg2DQboyczXH/hXoG1pDWEtyJmuZ41TcrEnlYVP1kCHb7iHi5N8Ihy7Dn3XFLzv+6vXYQGzX1Bf4L1NpkCcFJqgBcksrR+uE4" +
		"jI1DxK5Y13X2CwbTzUm44nKcl3C1rpuvYYxhqKZOP2a/biMcwAj3SyKrEjYyMA3Quyv2B0OoRPUCgYEFCGC3TuCq/kPoSaSrpySG" +
		"5NfZTVeZQLyDTKFnJofWQr2HbZkT4fC2DJJwXm0n2MzlkoZ0klwQ9ju9gLqpacJYYsxNNT4XKrD7+RwUDgYVAkY6zezYJ7JraZzM" +
		"alTpZC18YpR7wBR3z85Z8qdWrtzGq3V/YaLYeK1+YdnZlVhyokMCgYEBEiZF1o2ApFRF/tOqlyaz9oHhpplOXQ81WkIVVcT49VBc" +
		"yAoesaJYbtI9Z4LHLQFfxfXDRPQfEH0AyUy/pNQcQjTotgnAz9iMZ6d/Cs/sMUPlo3Ynw9dDP/utkZcf2eevW1mPetmCNZjmaI0s" +
		"HXUhTeN/Pobg2mKHGBB6ayJRoHI=";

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
