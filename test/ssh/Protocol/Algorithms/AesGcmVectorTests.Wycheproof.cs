// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <content>The Wycheproof set.</content>
public sealed partial class AesGcmVectorTests
{
	private static readonly WycheproofGroup[] _wycheproof = LoadWycheproof();

	public static TheoryData<int> WycheproofEncryptions => WycheproofRows(static vector => vector.Passes);

	public static TheoryData<int> WycheproofDecryptions => WycheproofRows(static _ => true);

	// SSH has AES-128 and AES-256 with a 96-bit nonce and a 128-bit tag (RFC 5647 sections 6 and 7.1), so every group
	// with a 192-bit key or another IV size cannot be expressed.
	[Fact]
	[Trait("Case", "TC-VECTORS-001")]
	public void WycheproofSet_RunsTheGroupsSshCanExpress_AndNoOther()
	{
		WycheproofGroup[] run = [.. _wycheproof.Where(IsExpressible)];

		// An "acceptable" result would need a rule of its own; this set has none.
		Assert.Equal(["invalid", "valid"], _wycheproof.SelectMany(static group => group.Results).Distinct().Order(StringComparer.Ordinal));
		Assert.Equal([(128, 96, 128, 67), (256, 96, 128, 66)],
			run.Select(static group => (group.KeyBits, group.IvBits, group.TagBits, group.Vectors.Length)));
		Assert.Equal(316, _wycheproof.Sum(static group => group.Vectors.Length));
		Assert.All(_wycheproof.Except(run), static group => Assert.True(group.KeyBits == 192 || group.IvBits != 96));
		Assert.Equal((79, 133), (WycheproofEncryptions.Count, WycheproofDecryptions.Count));
	}

	[Theory]
	[MemberData(nameof(WycheproofEncryptions))]
	[Trait("Case", "TC-VECTORS-001")]
	public void WycheproofValidVector_EncryptsToTheCiphertextAndTag(int test) => AssertEncrypts(FindWycheproof(test));

	[Theory]
	[MemberData(nameof(WycheproofDecryptions))]
	[Trait("Case", "TC-VECTORS-001")]
	public void WycheproofVector_DecryptsOrIsRejected_AsItsResultSays(int test) => AssertDecrypts(FindWycheproof(test));

	private static bool IsExpressible(WycheproofGroup group) =>
		group is { KeyBits: 128 or 256, IvBits: 96, TagBits: TAG * 8 };

	private static TheoryData<int> WycheproofRows(Func<Vector, bool> wanted) =>
		[.. _wycheproof.Where(IsExpressible).SelectMany(static group => group.Vectors).Where(wanted).Select(static vector => vector.Id)];

	private static Vector FindWycheproof(int test) =>
		_wycheproof.SelectMany(static group => group.Vectors).Single(vector => vector.Id == test);

	private static WycheproofGroup[] LoadWycheproof()
	{
		string path = Path.Combine(AppContext.BaseDirectory, "Vectors", "AesGcm", "Wycheproof", "aes_gcm_test.json");
		using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path));

		return
		[
			.. document.RootElement.GetProperty("testGroups").EnumerateArray().Select(static group =>
			{
				JsonElement[] tests = [.. group.GetProperty("tests").EnumerateArray()];

				return new WycheproofGroup(
					group.GetProperty("keySize").GetInt32(),
					group.GetProperty("ivSize").GetInt32(),
					group.GetProperty("tagSize").GetInt32(),
					[.. tests.Select(static test => test.GetProperty("result").GetString()!)],
					[.. tests.Select(static test => new Vector(
						test.GetProperty("tcId").GetInt32(),
						Bytes(test, "key"),
						Bytes(test, "iv"),
						Bytes(test, "aad"),
						Bytes(test, "msg"),
						Bytes(test, "ct"),
						Bytes(test, "tag"),
						test.GetProperty("result").GetString() == "valid"))]);
			}),
		];
	}

	private sealed record WycheproofGroup(int KeyBits, int IvBits, int TagBits, string[] Results, Vector[] Vectors);
}
