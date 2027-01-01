// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of object identifiers.</summary>
[Trait("Category", "Pending")]
public sealed class SnmpOidTests
{
	// RFC 2578 section 3.5: two to 128 sub-identifiers, each at most 2^32-1, the first 0, 1 or 2.
	[Theory]
	[InlineData("")]
	[InlineData("1")]
	[InlineData("3.1")]
	[InlineData("1.40")]
	[InlineData("1.3.4294967296")]
	[InlineData("1.3..6")]
	[InlineData("1.3.x")]
	public void Constructor_RefusesBadText(string text) => Assert.Throws<ArgumentException>(() => new SnmpOid(text));

	// V22: 129 sub-identifiers.
	[Fact]
	public void Constructor_RefusesMoreThan128Arcs() => Assert.Throws<ArgumentException>(static () => new SnmpOid("1.3" + string.Concat(Enumerable.Repeat(".1", 127))));

	[Fact]
	public void FromArcs_GivesTheDottedText() => Assert.Equal("1.3.6.1", SnmpOid.FromArcs([1, 3, 6, 1]).Value);

	// The order is by sub-identifier, not by text (RFC 3416 section 2.1).
	[Theory]
	[InlineData("1.3.9", "1.3.10")]
	[InlineData("1.3", "1.3.0")]
	public void CompareTo_OrdersByArc(string lower, string higher) => Assert.True(new SnmpOid(lower) < new SnmpOid(higher));

	[Theory]
	[InlineData("1.3.6.1.2", "1.3.6.1", true)]
	[InlineData("1.3.6.1", "1.3.6.1", true)]
	[InlineData("1.3.6.10", "1.3.6.1", false)]
	public void StartsWith_ComparesWholeArcs(string oid, string prefix, bool expected) => Assert.Equal(expected, new SnmpOid(oid).StartsWith(new SnmpOid(prefix)));
}
