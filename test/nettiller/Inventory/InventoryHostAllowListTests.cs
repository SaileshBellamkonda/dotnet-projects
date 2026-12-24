// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Which hosts a rule allows, which rules are refused, and the one form of an address that is checked and connected to.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryHostAllowListTests
{
	[Theory]
	[InlineData("192.0.2.10", true)]
	[InlineData("192.0.2.11", false)]
	[InlineData("198.51.100.7", true)]
	[InlineData("2001:db8::1", true)]
	[InlineData("edge-1", true)]
	[InlineData("example.net", true)]
	[InlineData("SW1.Example.NET.", true)]
	[InlineData("badexample.net", false)]
	[InlineData("example.net.attacker.test", false)]
	[InlineData("sw1.example.org", true)]
	[InlineData("example.org", false)]
	public void Allows_AHost_WhenARuleOfItsKindMatches(string host, bool allowed)
	{
		InventoryHostAllowList list = new(["192.0.2.10", "198.51.100.0/24", "2001:db8::/32", "edge-1", "example.net", ".example.org"]);

		Assert.Equal(allowed, list.Allows(host));
	}

	// A name rule never allows an address, and an address rule never a name that is spelled like it.
	[Fact]
	public void Allows_AnAddressByANameRule_IsNotAllowed() => Assert.False(new InventoryHostAllowList(["example.net"]).Allows("192.0.2.1"));

	[Theory]
	[InlineData("")]
	[InlineData("https://zq9mark")]
	[InlineData("192.0.2.1/24")]
	[InlineData("*.example.net")]
	public void Constructor_WithAWrongRule_ThrowsWithoutQuotingIt(string rule)
	{
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new InventoryHostAllowList(["example.net", rule]));

		Assert.DoesNotContain("zq9mark", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("example", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, new string[0], "AllowAnyHost")]
	[InlineData(true, new[] { "example.net" }, "AllowedHosts")]
	[InlineData(false, new[] { "192.0.2.1/24" }, "CIDR")]
	public void Check_WrongSettings_AddsAMessageThatNamesThem(bool allowAnyHost, string[] rules, string named)
	{
		List<string> failures = [];

		InventoryHostAllowList.Check(rules, allowAnyHost, failures);

		Assert.Contains(named, Assert.Single(failures), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true, new string[0])]
	[InlineData(false, new[] { "example.net", "192.0.2.0/24" })]
	public void Check_RightSettings_AddsNothing(bool allowAnyHost, string[] rules)
	{
		List<string> failures = [];

		InventoryHostAllowList.Check(rules, allowAnyHost, failures);

		Assert.Empty(failures);
	}

	[Theory]
	[InlineData("2001:0DB8:0000:0000:0000:0000:0000:0001", "2001:db8::1")]
	[InlineData("192.0.2.1", "192.0.2.1")]
	[InlineData("fe80::1%eth0", null)]
	[InlineData("example.net", null)]
	[InlineData(null, null)]
	public void CanonicalAddress_OfAText_GivesOneFormOrNothing(string? text, string? expected) =>
		Assert.Equal(expected, InventoryHostAllowList.CanonicalAddress(text));
}
