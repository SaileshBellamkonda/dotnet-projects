// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of reading the user of the security model from the credentials of a device, and of what knows the secrets.</summary>
public sealed class UsmCredentialTests
{
	internal const string COMMUNITY = "canary-community-7f3a";

	internal const string AUTH = "canary-auth-91bc";

	internal const string PRIV = "canary-priv-55de";

	internal static DeviceCredentials Credentials(string? user = "tester", string? auth = AUTH, string? priv = PRIV, string community = COMMUNITY)
	{
		Dictionary<string, string> secrets = new(StringComparer.Ordinal);
		if (auth is not null)
		{
			secrets["usm.auth-secret"] = auth;
		}

		if (priv is not null)
		{
			secrets["usm.priv-secret"] = priv;
		}

		return new DeviceCredentials(user, community) { Additional = secrets };
	}

	private static ArgumentException Refused(DeviceCredentials credentials, SnmpOptions? options = null)
	{
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => SnmpUsmCredentials.From(credentials, options ?? new SnmpOptions()));
		Assert.DoesNotContain("canary", refusal.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("short77", refusal.ToString(), StringComparison.Ordinal);
		return refusal;
	}

	[Fact]
	public void From_ByDefault_AuthenticatesWithSha256AndEncryptsWithAes()
	{
		UsmUser user = SnmpUsmCredentials.From(Credentials(), new SnmpOptions());

		Assert.Equal(("tester", SnmpAuthProtocol.Sha256, SnmpPrivProtocol.Aes128), (user.Name, user.AuthProtocol, user.PrivProtocol));
		Assert.Equal(Encoding.UTF8.GetBytes(AUTH), user.AuthPassword.ToArray());
		Assert.Equal(Encoding.UTF8.GetBytes(PRIV), user.PrivPassword.ToArray());
	}

	[Fact]
	public void From_WithoutPrivacy_TakesNoPrivacySecret()
	{
		UsmUser user = SnmpUsmCredentials.From(Credentials(), new SnmpOptions { AuthProtocol = SnmpAuthProtocol.Sha256, PrivProtocol = SnmpPrivProtocol.None });

		Assert.Equal((SnmpAuthProtocol.Sha256, SnmpPrivProtocol.None, 0), (user.AuthProtocol, user.PrivProtocol, user.PrivPassword.Length));
	}

	[Fact]
	public void From_WithoutSecurity_NeedsNoSecret()
	{
		UsmUser user = SnmpUsmCredentials.From(
			new DeviceCredentials("tester"), new SnmpOptions { AuthProtocol = SnmpAuthProtocol.None, PrivProtocol = SnmpPrivProtocol.None });

		Assert.Equal((0, 0), (user.AuthPassword.Length, user.PrivPassword.Length));
	}

	// The level is that of the options: a secret that is not there never lowers it.
	[Theory]
	[InlineData(null, PRIV, "usm.auth-secret")]
	[InlineData("short77", PRIV, "usm.auth-secret")]
	[InlineData(AUTH, null, "usm.priv-secret")]
	[InlineData(AUTH, "short77", "usm.priv-secret")]
	[InlineData(null, null, "usm.auth-secret")]
	public void From_AMissingOrShortSecret_IsRefused(string? auth, string? priv, string named) =>
		Assert.Contains(named, Refused(Credentials(auth: auth, priv: priv)).Message, StringComparison.Ordinal);

	[Fact]
	public void From_ASecretOfEightCharacters_IsTaken() =>
		Assert.Equal(8, SnmpUsmCredentials.From(Credentials(auth: "eight888"), new SnmpOptions()).AuthPassword.Length);

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("a-user-name-of-thirty-three-octet")]
	public void From_AUserNameThatCannotBeSent_IsRefused(string? name) =>
		Assert.Contains("user name", Refused(Credentials(user: name)).Message, StringComparison.Ordinal);

	[Fact]
	public void From_PrivacyWithoutAuthentication_IsRefused() =>
		Assert.Contains("authentication", Refused(Credentials(), new SnmpOptions { AuthProtocol = SnmpAuthProtocol.None }).Message, StringComparison.Ordinal);

	[Fact]
	public void From_AProtocolThatDoesNotExist_IsRefused()
	{
		_ = Refused(Credentials(), new SnmpOptions { AuthProtocol = (SnmpAuthProtocol)99 });
		_ = Refused(Credentials(), new SnmpOptions { PrivProtocol = (SnmpPrivProtocol)99 });
	}

	[Fact]
	public void TheContributor_GivesTheCommunityAndBothSecrets() =>
		Assert.Equal([COMMUNITY, AUTH, PRIV], new SnmpSecretsContributor(Credentials()).GetSecrets());

	[Fact]
	public void TheContributor_WithoutSecrets_GivesNone() =>
		Assert.All(new SnmpSecretsContributor(new DeviceCredentials("tester")).GetSecrets(), Assert.Null);

	[Fact]
	public void AMaskerWithTheContributor_ReplacesEverySecret()
	{
		SecretMasker masker = SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new SnmpSecretsContributor(Credentials())]);

		string masked = masker.Mask($"community {COMMUNITY}, authentication {AUTH}, privacy {PRIV}.");

		Assert.DoesNotContain("canary", masked, StringComparison.Ordinal);
		Assert.StartsWith("community ", masked, StringComparison.Ordinal);
	}

	[Fact]
	public void TheTextOfTheTypes_HoldsNoSecret()
	{
		DeviceCredentials credentials = Credentials();
		UsmUser user = SnmpUsmCredentials.From(credentials, new SnmpOptions());
		SnmpMessage message = new(SnmpVersion.V2c, Encoding.UTF8.GetBytes(COMMUNITY), new SnmpPdu(SnmpPduType.GetRequest, 1, 0, 0, []));

		string[] texts = [$"{credentials}", $"{user}", $"{message}", $"{new SnmpSecretsContributor(credentials)}", $"{new SnmpOptions()}"];

		Assert.All(texts, static text => Assert.DoesNotContain("canary", text, StringComparison.Ordinal));
	}
}
