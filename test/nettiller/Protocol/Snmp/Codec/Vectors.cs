// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>The byte vectors of the codec tests. Each is named for where it comes from.</summary>
internal static class Vectors
{
	// V11: the complete PDU of the example of RFC 3417 section 8.1, with its length in a longer form than needed.
	public const string RFC3417_GET_BULK = "a58200390204 54525d76 020101 020102 302b" +
		"300b 06072b060102010103 0500" +
		"300d 06092b0601020104160102 0500" +
		"300d 06092b0601020104160104 0500";

	// V12: derived by hand: a v2c GetRequest of sysDescr.0, community "public", request-id 1.
	public const string V2C_GET_SYS_DESCR = "302602010104067075626c6963a019020101020100020100300e300c06082b060102010101000500";

	public static byte[] Hex(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return Convert.FromHexString(text.Replace(" ", string.Empty, StringComparison.Ordinal));
	}
}
