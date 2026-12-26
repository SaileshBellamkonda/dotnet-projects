// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>AES-GCM against the published vectors of NIST ACVP-Server and Wycheproof (RFC 5647 sections 5.2 and 7.3).</summary>
/// <remarks>
/// A packet's associated data is always its 4-byte length field, and no vector has 4 bytes of it, so the packet methods
/// cannot take a vector. The vectors go through the <see cref="AesGcm"/> instance the cipher keys for a direction.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AesGcmVectorTests
{
	private const int TAG = 16;

	private static readonly Group[] _nist = Load("NistAcvp");

	public static TheoryData<int, int> Encryptions => Rows("encrypt");

	public static TheoryData<int, int> Decryptions => Rows("decrypt");

	// SSH has a 96-bit nonce and a 128-bit tag (RFC 5647 sections 6 and 7.1), so groups 2 and 4 cannot be expressed.
	[Fact]
	[Trait("Case", "TC-VECTORS-001")]
	public void NistSet_RunsGroups1And3_AndNoOther()
	{
		Assert.Equal([1, 2, 3, 4], _nist.Select(static group => group.Id));
		Assert.Equal([(1, 128, 96, 128), (2, 128, 120, 32), (3, 128, 96, 128), (4, 128, 120, 32)],
			_nist.Select(static group => (group.Id, group.KeyBits, group.IvBits, group.TagBits)));
		Assert.Equal([1, 3], _nist.Where(IsExpressible).Select(static group => group.Id));
		Assert.Equal((15, 15), (Encryptions.Count, Decryptions.Count));
		Assert.Equal(3, _nist.Where(IsExpressible).SelectMany(static group => group.Vectors).Count(static vector => !vector.Passes));
	}

	[Theory]
	[MemberData(nameof(Encryptions))]
	[Trait("Case", "TC-VECTORS-001")]
	public void Encryption_GivesThePublishedCiphertextAndTag(int group, int test) => AssertEncrypts(Find(group, test));

	[Theory]
	[MemberData(nameof(Decryptions))]
	[Trait("Case", "TC-VECTORS-001")]
	public void Decryption_GivesThePlaintext_OrRejectsTheVector(int group, int test) => AssertDecrypts(Find(group, test));

	private static SshAesGcmCipher Cipher(Vector vector) =>
		vector.Key.Length == 16 ? SshAesGcmCipher.AeadAes128 : SshAesGcmCipher.AeadAes256;

	private static void AssertEncrypts(Vector vector)
	{
		using ISshPacketEncryptor encryptor = Cipher(vector).CreateEncryptor(vector.Key, vector.Iv);
		byte[] ciphertext = new byte[vector.Plaintext.Length];
		byte[] tag = new byte[TAG];

		Keyed(encryptor, vector.Iv).Encrypt(vector.Iv, vector.Plaintext, ciphertext, tag, vector.Aad);

		Assert.Equal(vector.Ciphertext, ciphertext);
		Assert.Equal(vector.Tag, tag);
	}

	private static void AssertDecrypts(Vector vector)
	{
		using ISshPacketDecryptor decryptor = Cipher(vector).CreateDecryptor(vector.Key, vector.Iv);
		AesGcm gcm = Keyed(decryptor, vector.Iv);
		byte[] plaintext = new byte[vector.Ciphertext.Length];
		void Decrypt() => gcm.Decrypt(vector.Iv, vector.Ciphertext, vector.Tag, plaintext, vector.Aad);

		if (vector.Passes)
		{
			Decrypt();
			Assert.Equal(vector.Plaintext, plaintext);
		}
		else
		{
			Assert.Throws<AuthenticationTagMismatchException>(Decrypt);
			Assert.All(plaintext, static value => Assert.Equal(0, value));
		}
	}

	/// <summary>Gets the <see cref="AesGcm"/> of a direction, after checking that its nonce is the given IV.</summary>
	private static AesGcm Keyed(object direction, byte[] iv)
	{
		Assert.Equal(iv, (byte[])Field(direction, "_nonce"));

		return (AesGcm)Field(direction, "_gcm");
	}

	private static object Field(object direction, string name) =>
		direction.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(direction)!;

	private static bool IsExpressible(Group group) => group is { KeyBits: 128, IvBits: 96, TagBits: TAG * 8 };

	private static TheoryData<int, int> Rows(string direction)
	{
		TheoryData<int, int> rows = [];

		foreach (Group group in _nist.Where(group => IsExpressible(group) && group.Direction == direction))
		{
			foreach (Vector vector in group.Vectors)
			{
				rows.Add(group.Id, vector.Id);
			}
		}

		return rows;
	}

	private static Vector Find(int group, int test) =>
		_nist.Single(item => item.Id == group).Vectors.Single(item => item.Id == test);

	// The ACVP layout: the inputs are in prompt.json, the answers in expectedResults.json under the same ids.
	private static Group[] Load(string set)
	{
		string folder = Path.Combine(AppContext.BaseDirectory, "Vectors", "AesGcm", set);
		using JsonDocument prompt = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "prompt.json")));
		using JsonDocument results = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "expectedResults.json")));
		Dictionary<int, JsonElement> answers = results.RootElement.GetProperty("testGroups").EnumerateArray()
			.SelectMany(static group => group.GetProperty("tests").EnumerateArray())
			.ToDictionary(static answer => answer.GetProperty("tcId").GetInt32());

		return
		[
			.. prompt.RootElement.GetProperty("testGroups").EnumerateArray().Select(group => new Group(
				group.GetProperty("tgId").GetInt32(),
				group.GetProperty("direction").GetString()!,
				group.GetProperty("keyLen").GetInt32(),
				group.GetProperty("ivLen").GetInt32(),
				group.GetProperty("tagLen").GetInt32(),
				[.. group.GetProperty("tests").EnumerateArray().Select(test => Read(test, answers[test.GetProperty("tcId").GetInt32()]))])),
		];
	}

	private static Vector Read(JsonElement input, JsonElement answer)
	{
		// A rejected decryption has "testPassed": false and no plaintext.
		bool passes = !answer.TryGetProperty("testPassed", out JsonElement passed) || passed.GetBoolean();

		return new Vector(
			input.GetProperty("tcId").GetInt32(),
			Bytes(input, "key"),
			Bytes(input, "iv"),
			Bytes(input, "aad"),
			Bytes(input, "pt", answer),
			Bytes(input, "ct", answer),
			Bytes(input, "tag", answer),
			passes);
	}

	private static byte[] Bytes(JsonElement input, string name, JsonElement? answer = null)
	{
		if (input.TryGetProperty(name, out JsonElement value) || (answer?.TryGetProperty(name, out value) ?? false))
		{
			return Convert.FromHexString(value.GetString()!);
		}

		return [];
	}

	private sealed record Group(int Id, string Direction, int KeyBits, int IvBits, int TagBits, Vector[] Vectors);

	private sealed record Vector(int Id, byte[] Key, byte[] Iv, byte[] Aad, byte[] Plaintext, byte[] Ciphertext, byte[] Tag, bool Passes);
}
