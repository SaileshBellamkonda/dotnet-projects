// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of the cache of user keys.</summary>
public sealed class UsmKeyCacheTests
{
	private static byte[] Expected(string password) => UsmKeyLocalizer.DeriveUserKey(SnmpAuthProtocol.Sha1, System.Text.Encoding.UTF8.GetBytes(password));

	private static byte[] Get(UsmKeyCache cache, string password) => cache.GetUserKey(SnmpAuthProtocol.Sha1, System.Text.Encoding.UTF8.GetBytes(password));

	[Fact]
	public void AKey_IsACopy_WhichTheCallerMayClear()
	{
		using UsmKeyCache cache = new();
		byte[] first = Get(cache, "maplesyrup");
		Array.Clear(first);
		byte[] second = Get(cache, "maplesyrup");
		Array.Clear(second);

		Assert.Equal(Expected("maplesyrup"), Get(cache, "maplesyrup"));
	}

	[Fact]
	public void ProtocolsAndPasswords_HaveKeysOfTheirOwn()
	{
		using UsmKeyCache cache = new(1);

		Assert.Equal(Expected("maplesyrup"), Get(cache, "maplesyrup"));
		Assert.Equal(Expected("newsyrup"), Get(cache, "newsyrup"));
		Assert.Equal(Expected("maplesyrup"), Get(cache, "maplesyrup"));
		Assert.Equal(32, cache.GetUserKey(SnmpAuthProtocol.Sha256, "maplesyrup"u8).Length);
	}

	[Fact]
	public void ADisposedCache_GivesNothing()
	{
		UsmKeyCache cache = new();
		_ = Get(cache, "maplesyrup");

		cache.Dispose();

		_ = Assert.Throws<ObjectDisposedException>(() => Get(cache, "maplesyrup"));
	}
}
