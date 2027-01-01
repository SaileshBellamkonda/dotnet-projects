// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of the message authentication codes.</summary>
[Trait("Category", "Pending")]
public sealed class UsmAuthenticationTests
{
	private const int MAC_OFFSET = 55;

	// RFC 2202 sections 2 and 3, case 5: HMAC cut to 12 octets.
	[Theory]
	[InlineData("Md5", 16, "56461ef2342edc00f9bab995")]
	[InlineData("Sha1", 20, "4c1a03424b55e07fe7f27be1")]
	public void Compute_CutsToTheVector(string name, int keyLength, string expected)
	{
		byte[] mac = new byte[12];

		UsmAuthenticator.Compute(Enum.Parse<SnmpAuthProtocol>(name), Enumerable.Repeat((byte)0x0C, keyLength).ToArray(), "Test With Truncation"u8, mac);

		Assert.Equal(UsmVectors.Hex(expected), mac);
	}

	// RFC 3414 sections 6.3.1 and 7.3.1 and RFC 7860 section 4.2.1: the code is put where the zeros were.
	[Theory]
	[InlineData("Sha1", UsmVectors.SHA_MAPLE, UsmVectors.AUTH_ZEROED, "1b3069bb168d4692f51cf151")]
	[InlineData("Md5", UsmVectors.MD5_MAPLE, UsmVectors.AUTH_ZEROED, "683de7872e04d43a068d1bbf")]
	[InlineData("Sha256", UsmVectors.SHA256_MAPLE, UsmVectors.SHA256_ZEROED, "9500b21725c3c1b2b719c9925febf4922f314cc530e1bfc8")]
	public void Sign_PutsTheCodeIntoItsField(string name, string key, string zeroed, string expected)
	{
		byte[] message = UsmVectors.Hex(zeroed);
		byte[] mac = UsmVectors.Hex(expected);

		UsmAuthenticator.Sign(Enum.Parse<SnmpAuthProtocol>(name), UsmVectors.Hex(key), message, MAC_OFFSET);

		byte[] signed = UsmVectors.Hex(zeroed);
		mac.CopyTo(signed, MAC_OFFSET);
		Assert.Equal(signed, message);
	}

	// RFC 3414 section 6.3.2: a changed bit of the code or of the message fails, and so does another length.
	[Theory]
	[InlineData(-1, 12, true)]
	[InlineData(MAC_OFFSET, 12, false)]
	[InlineData(MAC_OFFSET + 11, 12, false)]
	[InlineData(0, 12, false)]
	[InlineData(113, 12, false)]
	[InlineData(-1, 11, false)]
	[InlineData(-1, 13, false)]
	public void Verify_AcceptsOnlyTheExactMessage(int flipped, int length, bool expected)
	{
		byte[] message = UsmVectors.Hex(UsmVectors.AUTH_ZEROED);
		UsmVectors.Hex("1b3069bb168d4692f51cf151").CopyTo(message, MAC_OFFSET);
		if (flipped >= 0)
		{
			message[flipped] ^= 1;
		}

		Assert.Equal(expected, UsmAuthenticator.Verify(SnmpAuthProtocol.Sha1, UsmVectors.Hex(UsmVectors.SHA_MAPLE), message, MAC_OFFSET, length));
	}

	// RFC 7860 section 4.
	[Theory]
	[InlineData("Md5", 12)]
	[InlineData("Sha1", 12)]
	[InlineData("Sha256", 24)]
	[InlineData("Sha384", 32)]
	[InlineData("Sha512", 48)]
	public void MacLength_IsThatOfTheProtocol(string name, int expected) => Assert.Equal(expected, UsmAuthenticator.MacLength(Enum.Parse<SnmpAuthProtocol>(name)));
}
