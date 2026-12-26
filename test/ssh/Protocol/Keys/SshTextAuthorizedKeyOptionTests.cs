// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The attributes the options of a text <c>authorized_keys</c> line become.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshTextAuthorizedKeyOptionTests
{
	private static readonly SshPublicKey _key = KeyFixtures.PublicKey();
	private static readonly string _text = $"{_key.KeyType} {Convert.ToBase64String(_key.Blob.Span)}";

	[Theory]
	[InlineData("no-pty", "pty@gold-bull.in=")]
	[InlineData("no-agent-forwarding", "agent=")]
	[InlineData("no-X11-forwarding", "x11=")]
	[InlineData("no-port-forwarding", "port-forward=;reverse-forward=")]
	[InlineData("no-user-rc,user-rc", "")]
	[InlineData("pty,agent-forwarding,X11-forwarding,port-forwarding", "")]
	[InlineData("from=\"192.0.2.1\"", "from=192.0.2.1")]
	[InlineData("permitopen=\"db.example:5432\",permitopen=\"[2001:db8::1]:22\"", "permit-open@gold-bull.in=db.example:5432,[2001:db8::1]:22")]
	[InlineData("permitlisten=\"8080\",permitlisten=\"localhost:22000\"", "permit-listen@gold-bull.in=8080,localhost:22000")]
	[Trait("Case", "TC-AUTHKEYS-003")]
	public void Option_BecomesItsAttributes(string options, string attributes)
	{
		SshAuthorizedKey key = Read(options);

		Assert.Equal(attributes, Text(key));
		Assert.All(key.Options, static option => Assert.True(option.IsCritical));
		Assert.Null(key.Expires);
	}

	[Theory]
	[InlineData("restrict", "pty@gold-bull.in=;agent=;x11=;port-forward=;reverse-forward=")]
	[InlineData("restrict,pty", "agent=;x11=;port-forward=;reverse-forward=")]
	[InlineData("restrict,agent-forwarding,X11-forwarding,port-forwarding", "pty@gold-bull.in=")]
	[InlineData("pty,restrict,no-pty", "pty@gold-bull.in=;agent=;x11=;port-forward=;reverse-forward=")]
	[InlineData(
		"restrict,agent-forwarding,no-agent-forwarding,X11-forwarding,no-x11-forwarding,port-forwarding,no-port-forwarding",
		"pty@gold-bull.in=;agent=;x11=;port-forward=;reverse-forward=")]
	[Trait("Case", "TC-AUTHKEYS-006")]
	public void Restrict_RefusesEverythingThatIsNotLifted(string options, string attributes) =>
		Assert.Equal(attributes, Text(Read(options)));

	[Theory]
	[InlineData("192.0.2.1,2001:db8::1", true)]
	[InlineData("192.0.2.0/24,2001:db8::/32", true)]
	[InlineData("host.example", false)]
	[InlineData("192.0.2.*", false)]
	[InlineData("!192.0.2.1", false)]
	[InlineData("192.0.2.1,!192.0.2.2", false)]
	[InlineData("192.0.2.1/24", false)]
	[InlineData("192.0.2.0/33", false)]
	[InlineData("192.0.2", false)]
	[InlineData("010.0.0.1", false)]
	[InlineData("fe80::1%eth0", false)]
	[InlineData("192.0.2.1,", false)]
	[InlineData("", false)]
	[Trait("Case", "TC-AUTHKEYS-005")]
	public void From_TakesLiteralAddressesAndNetworksOnly(string value, bool read) => Assert.Equal(read, TryRead($"from=\"{value}\"") is not null);

	[Theory]
	[InlineData("permitopen", "db.example:5432", true)]
	[InlineData("permitopen", "192.0.2.1:80", true)]
	[InlineData("permitopen", "5432", false)]
	[InlineData("permitopen", "db.example", false)]
	[InlineData("permitopen", "db.example:*", false)]
	[InlineData("permitopen", "*.example:80", false)]
	[InlineData("permitopen", "2001:db8::1:80", false)]
	[InlineData("permitopen", "[192.0.2.1]:80", false)]
	[InlineData("permitopen", "a:1,b:2", false)]
	[InlineData("permitopen", "db.example:0", false)]
	[InlineData("permitopen", "db.example:65536", false)]
	[InlineData("permitopen", ":80", false)]
	[InlineData("permitlisten", "65535", true)]
	[InlineData("permitlisten", "[::1]:22000", true)]
	[InlineData("permitlisten", "*", false)]
	[InlineData("permitlisten", "*:80", false)]
	[Trait("Case", "TC-AUTHKEYS-005")]
	public void Permit_TakesExactHostsAndPortsOnly(string name, string value, bool read) =>
		Assert.Equal(read, TryRead($"{name}=\"{value}\"") is not null);

	// The zone is two hours ahead of UTC, so that a time without Z is told from one with it.
	[Theory]
	[InlineData("20270131Z", "2027-01-31T00:00:00+00:00")]
	[InlineData("202701311230Z", "2027-01-31T12:30:00+00:00")]
	[InlineData("20270131123059Z", "2027-01-31T12:30:59+00:00")]
	[InlineData("20270131", "2027-01-30T22:00:00+00:00")]
	[InlineData("202701311230", "2027-01-31T10:30:00+00:00")]
	[InlineData("2027013", null)]
	[InlineData("2027013112", null)]
	[InlineData("20271301", null)]
	[InlineData("20270131z", null)]
	[InlineData("2027-01-31", null)]
	[InlineData("00010101", null)]
	[Trait("Case", "TC-AUTHKEYS-005")]
	public void ExpiryTime_IsInUtcWithZ_AndInTheLocalZoneWithout(string value, string? expected)
	{
		SshAuthorizedKey? key = TryRead($"expiry-time=\"{value}\"");

		Assert.Equal(expected, key?.Expires?.ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture));
	}

	private static string Text(SshAuthorizedKey key) => string.Join(';', key.Options.Select(static option => $"{option.Name}={option.Value}"));

	private static SshAuthorizedKey Read(string options)
	{
		SshAuthorizedKey? key = TryRead(options);
		Assert.NotNull(key);

		return key;
	}

	private static SshAuthorizedKey? TryRead(string options) => SshTextAuthorizedKeys.ParseLine(
		Encoding.UTF8.GetBytes($"{options} {_text}"),
		out _,
		new SshKeyStoreOptions { TimeProvider = new TwoHoursAhead() });

	private sealed class TwoHoursAhead : TimeProvider
	{
		public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test");
	}
}
