// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of the refusal of MD5 and DES. The platform is replaced, so it does not decide the results.</summary>
public sealed class UsmLegacyOptionTests
{
	private sealed class Platform(Exception? refusal) : IUsmAlgorithmProvider
	{
		public int Probes { get; private set; }

		public Exception? ProbeMd5() => Probe();

		public Exception? ProbeDes() => Probe();

		private Exception? Probe()
		{
			Probes++;
			return refusal;
		}
	}

	private static UsmUser User(SnmpAuthProtocol auth, SnmpPrivProtocol priv) => new("tester", auth, "maplesyrup"u8.ToArray(), priv, "maplesyrup"u8.ToArray());

	[Fact]
	public void TheOptions_AreOffByDefault() => Assert.Equal((false, false), (new SnmpOptions().AllowLegacyMd5, new SnmpOptions().AllowLegacyDes));

	[Theory]
	[InlineData("Md5", "None", "AllowLegacyMd5")]
	[InlineData("Md5", "Aes128", "AllowLegacyMd5")]
	[InlineData("Sha1", "Des", "AllowLegacyDes")]
	public void ALegacyProtocol_WithItsOptionOff_IsRefused_NamingTheOption(string auth, string priv, string option)
	{
		Platform platform = new(null);
		UsmUser user = User(Enum.Parse<SnmpAuthProtocol>(auth), Enum.Parse<SnmpPrivProtocol>(priv));

		DeviceUnsupportedException refusal = Assert.Throws<DeviceUnsupportedException>(() => UsmLegacyPolicy.EnsureUsable(user, new SnmpOptions(), platform));

		Assert.Contains(option, refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, platform.Probes);
	}

	[Theory]
	[InlineData("Md5", "None", "This platform does not provide MD5, which SNMPv3 authentication with MD5 needs.")]
	[InlineData("Sha1", "Des", "This platform does not provide DES, which SNMPv3 privacy with DES needs.")]
	public void AnAllowedProtocol_ThatThePlatformRefuses_IsRefused(string auth, string priv, string message)
	{
		CryptographicException cause = new("refused");
		UsmUser user = User(Enum.Parse<SnmpAuthProtocol>(auth), Enum.Parse<SnmpPrivProtocol>(priv));

		DeviceUnsupportedException refusal = Assert.Throws<DeviceUnsupportedException>(
			() => UsmLegacyPolicy.EnsureUsable(user, new SnmpOptions { AllowLegacyMd5 = true, AllowLegacyDes = true }, new Platform(cause)));

		Assert.Equal(message, refusal.Message);
		Assert.Same(cause, refusal.InnerException);
	}

	[Fact]
	public void AllowedProtocols_ThatThePlatformRuns_Pass()
	{
		Platform platform = new(null);

		UsmLegacyPolicy.EnsureUsable(User(SnmpAuthProtocol.Md5, SnmpPrivProtocol.Des), new SnmpOptions { AllowLegacyMd5 = true, AllowLegacyDes = true }, platform);

		Assert.Equal(2, platform.Probes);
	}

	[Fact]
	public void OtherProtocols_NeedNoOption()
	{
		Platform platform = new(new CryptographicException("refused"));

		UsmLegacyPolicy.EnsureUsable(User(SnmpAuthProtocol.Sha256, SnmpPrivProtocol.Aes128), new SnmpOptions(), platform);

		Assert.Equal(0, platform.Probes);
	}
}
