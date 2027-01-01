// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of the key derivation.</summary>
[Trait("Category", "Pending")]
public sealed class UsmKeyLocalizationTests
{
	private static byte[] Localized(SnmpAuthProtocol protocol, string password)
	{
		byte[] userKey = UsmKeyLocalizer.DeriveUserKey(protocol, Encoding.UTF8.GetBytes(password));
		return UsmKeyLocalizer.Localize(protocol, userKey, UsmVectors.Hex(UsmVectors.ENGINE_ID));
	}

	// RFC 3414 appendix A.3.1, A.3.2 and A.5: the user key and the localized key.
	[Theory]
	[InlineData("Md5", "maplesyrup", "9faf3283884e92834ebc9847d8edd963", UsmVectors.MD5_MAPLE)]
	[InlineData("Sha1", "maplesyrup", "9fb5cc0381497b3793528939ff788d5d79145211", UsmVectors.SHA_MAPLE)]
	[InlineData("Md5", "newsyrup", "01add273107c4e596b4b00f82b1d42a7", "87021d7bd9d101ba05ea6e3bf9d9bd4a")]
	[InlineData("Sha1", "newsyrup", "3a51a6d736aa347b83dc4a87e3e55ee4d698ac71", UsmVectors.SHA_NEW)]
	public void Keys_MatchTheVectors(string name, string password, string userKey, string localized)
	{
		SnmpAuthProtocol protocol = Enum.Parse<SnmpAuthProtocol>(name);

		Assert.Equal(UsmVectors.Hex(userKey), UsmKeyLocalizer.DeriveUserKey(protocol, Encoding.UTF8.GetBytes(password)));
		Assert.Equal(UsmVectors.Hex(localized), Localized(protocol, password));
	}

	// Derived with the base class library: the construction of RFC 3414 appendix A.2 with SHA-256.
	[Fact]
	public void Sha256_MatchesTheDerivedVector()
	{
		Assert.Equal(UsmVectors.Hex("ab51014d1e077f6017df2b12bee5f5aa72993177e9bb569c4dff5a4ca0b4afac"), UsmKeyLocalizer.DeriveUserKey(SnmpAuthProtocol.Sha256, "maplesyrup"u8));
		Assert.Equal(UsmVectors.Hex(UsmVectors.SHA256_MAPLE), Localized(SnmpAuthProtocol.Sha256, "maplesyrup"));
	}

	// RFC 7860 section 9.3: the same construction with the hash of the protocol. No text has a vector, so the test writes it out.
	[Theory]
	[InlineData("Sha384")]
	[InlineData("Sha512")]
	public void LongerHashes_FollowTheSameConstruction(string name)
	{
		byte[] password = "maplesyrup"u8.ToArray();
		byte[] expanded = new byte[1_048_576];
		for (int i = 0; i < expanded.Length; i++)
		{
			expanded[i] = password[i % password.Length];
		}

		Func<byte[], byte[]> hash = name == "Sha384" ? SHA384.HashData : SHA512.HashData;
		byte[] userKey = hash(expanded);
		byte[] localized = hash([.. userKey, .. UsmVectors.Hex(UsmVectors.ENGINE_ID), .. userKey]);

		Assert.Equal(localized, Localized(Enum.Parse<SnmpAuthProtocol>(name), "maplesyrup"));
	}

	// RFC 3414 section 11.2: a password and its repetition give one key.
	[Fact]
	public void ARepeatedPassword_GivesTheSameKey() =>
		Assert.Equal(UsmKeyLocalizer.DeriveUserKey(SnmpAuthProtocol.Sha1, "bertbert"u8), UsmKeyLocalizer.DeriveUserKey(SnmpAuthProtocol.Sha1, "bertbertbert"u8));

	// RFC 3414 section 11.2: at least eight characters.
	[Theory]
	[InlineData("")]
	[InlineData("seven77")]
	public void AShortPassword_IsRefused(string password) =>
		Assert.Throws<ArgumentException>(() => UsmKeyLocalizer.DeriveUserKey(SnmpAuthProtocol.Sha1, Encoding.UTF8.GetBytes(password)));
}
