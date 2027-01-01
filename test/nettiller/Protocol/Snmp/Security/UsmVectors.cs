// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The byte vectors of the security tests. Those of RFC 3414 appendix A are copied; the messages and ciphertexts were derived by hand from the RFCs with the base class library and OpenSSL, without the package.</summary>
internal static class UsmVectors
{
	public const string ENGINE_ID = "000000000000000000000002";

	// RFC 3414 appendix A.3 and A.5, localized to that engine: the password "maplesyrup", then "newsyrup".
	public const string MD5_MAPLE = "526f5eed9fcce26f8964c2930787d82b";

	public const string SHA_MAPLE = "6695febc9288e36282235fc7151f128497b38f3f";

	public const string SHA_NEW = "78e2dcce79d59403b58c1bbaa5bff46391f1cd25";

	public const string SHA256_MAPLE = "8982e0e549e866db361a6b625d84cccc11162d453ee8ce3a6445c2d6776f0f8b";

	// The discovery request: message id 1, maximum size 65507, request id 1.
	public const string DISCOVERY = "3038020103300e020101020300ffe30401040201030410300e0400020100020100040004000400301104000400a00b02" +
		"01010201000201003000";

	// A GetRequest with authentication and the code field zeroed: message id 2, boots 1, time 2, user "tester".
	public const string AUTH_ZEROED = "3070020103300e020102020300ffe3040105020103042e302c040c000000000000000000000002020101020102040674" +
		"6573746572040c0000000000000000000000000400302b040c0000000000000000000000020400a01902010102010002" +
		"0100300e300c06082b060102010101000500";

	// The scoped PDU of that request, and its AES-CFB128 encryption under SHA_NEW with boots 1, time 2 and salt 1.
	public const string SCOPED = "302b040c0000000000000000000000020400a019020101020100020100300e300c06082b060102010101000500";

	public const string AES_CIPHER = "f739259220119d5292420164ba7bcf283fb7194c77893bcaf6a88f745570caf0ed74dbafd4ed8e268fe5a83c89";

	// The whole message with authentication (SHA_MAPLE) and privacy.
	public const string AUTH_PRIV = "307a020103300e020102020300ffe304010702010304363034040c000000000000000000000002020101020102040674" +
		"6573746572040c9424c62081947f028cc0080904080000000000000001042df739259220119d5292420164ba7bcf283f" +
		"b7194c77893bcaf6a88f745570caf0ed74dbafd4ed8e268fe5a83c89";

	// The scoped PDU padded with zeros to 48 octets, encrypted with CBC-DES under SHA_NEW with salt 00000001 00000002.
	public const string DES_CIPHER = "64541d11e5ca77cad041924e1462e83d6913e5805cfbf608eadabba83a16e7f53c040865eb8b824a1af5f515119a397a";

	// As AUTH_ZEROED with a 24-octet field, for SHA-256.
	public const string SHA256_ZEROED = "307c020103300e020102020300ffe3040105020103043a3038040c000000000000000000000002020101020102040674" +
		"657374657204180000000000000000000000000000000000000000000000000400302b040c0000000000000000000000" +
		"020400a019020101020100020100300e300c06082b060102010101000500";

	public static byte[] Hex(string text) => Convert.FromHexString(text);
}
