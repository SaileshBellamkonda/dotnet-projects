// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental message replay

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the default matcher of recorded messages: what it ignores (white space, the order of attributes and properties, the values of volatile names, masked values) and what stays a difference.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CanonicalPayloadMatcherTests
{
	private static readonly CanonicalPayloadMatcher _matcher = new();

	/// <summary>Payloads that differ only in what the matcher ignores match.</summary>
	/// <param name="format">The format.</param>
	/// <param name="recorded">The recorded text.</param>
	/// <param name="actual">The text that was sent.</param>
	[Theory]
	[InlineData(PayloadFormat.Json, "{\"a\":1,\"b\":[true,null]}", "{ \"b\" : [ true, null ], \"a\" : 1 }")]
	[InlineData(PayloadFormat.Json, "{\"message-id\":\"1\",\"Timestamp\":5,\"v\":2}", "{\"message-id\":\"9\",\"Timestamp\":{\"x\":1},\"v\":2}")]
	[InlineData(PayloadFormat.Json, "{\"password\":\"********\"}", "{\"password\":\"open-sesame\"}")]
	[InlineData(PayloadFormat.Xml, "<rpc message-id=\"1\" a=\"2\"><get/></rpc>", "<rpc a=\"2\"   message-id=\"7\">\n  <get></get>\n</rpc>")]
	[InlineData(PayloadFormat.Xml, "<r><time>1</time><v> x </v></r>", "<r><time>2</time><v>x</v><!-- note --></r>")]
	[InlineData(PayloadFormat.Xml, "<r><secret>********</secret><a k=\"********\"/></r>", "<r><secret><inner>v</inner></secret><a k=\"v\"/></r>")]
	[InlineData(PayloadFormat.Xml, "<a:r xmlns:a=\"urn:x\"/>", "<b:r xmlns:b=\"urn:x\"/>")]
	[InlineData(PayloadFormat.Text, "show version\n", "  show version")]
	[InlineData(PayloadFormat.Text, "********", "anything")]
	public void Matches_WhatItIgnores_IsNoDifference(PayloadFormat format, string recorded, string actual) =>
		Assert.True(_matcher.Matches(new OperationPayload(format, recorded), new OperationPayload(format, actual)));

	/// <summary>Real differences, and texts that cannot be parsed, do not match.</summary>
	/// <param name="format">The format.</param>
	/// <param name="recorded">The recorded text.</param>
	/// <param name="actual">The text that was sent.</param>
	[Theory]
	[InlineData(PayloadFormat.Json, "{\"a\":1}", "{\"a\":2}")]
	[InlineData(PayloadFormat.Json, "{\"a\":1}", "{\"a\":\"1\"}")]
	[InlineData(PayloadFormat.Json, "{\"a\":1}", "{\"a\":1,\"b\":1}")]
	[InlineData(PayloadFormat.Json, "{\"a\":1}", "{\"b\":1}")]
	[InlineData(PayloadFormat.Json, "[1,2]", "[2,1]")]
	[InlineData(PayloadFormat.Json, "[1]", "[1,2]")]
	[InlineData(PayloadFormat.Json, "{\"a\":1}", "{\"a\":")]
	[InlineData(PayloadFormat.Xml, "<r><a/><b/></r>", "<r><b/><a/></r>")]
	[InlineData(PayloadFormat.Xml, "<r a=\"1\"/>", "<r a=\"2\"/>")]
	[InlineData(PayloadFormat.Xml, "<r a=\"1\"/>", "<r b=\"1\"/>")]
	[InlineData(PayloadFormat.Xml, "<r>x</r>", "<r><x/></r>")]
	[InlineData(PayloadFormat.Xml, "<r/>", "<s/>")]
	[InlineData(PayloadFormat.Xml, "<r/>", "<r>")]
	[InlineData(PayloadFormat.Xml, "<r/>", "<!DOCTYPE r [<!ENTITY e \"v\">]><r>&e;</r>")]
	[InlineData(PayloadFormat.Text, "show version", "show clock")]
	[InlineData(PayloadFormat.Text, null, "show clock")]
	[InlineData(PayloadFormat.Json, "{\"a\":\"x\"}", "{\"a\":\"y\"}")]
	[InlineData(PayloadFormat.Xml, "<r a=\"1\"/>", "<r a=\"1\" b=\"2\"/>")]
	[InlineData(PayloadFormat.Xml, "<r>x<a/></r>", "<r><a/>x</r>")]
	[InlineData(PayloadFormat.Xml, "<r><a/></r>", "<r><a/><a/></r>")]
	public void Matches_RealDifferences_AreRefused(PayloadFormat format, string? recorded, string actual) =>
		Assert.False(_matcher.Matches(new OperationPayload(format, recorded!), new OperationPayload(format, actual)));

	/// <summary>The volatile names are an option: none means that every value counts, and others replace the defaults.</summary>
	[Fact]
	public void Matches_WithVolatileNamesOfItsOwn_IgnoresOnlyThose()
	{
		// Arrange
		OperationPayload recorded = new(PayloadFormat.Json, "{\"id\":1,\"seq\":1}");
		OperationPayload otherId = new(PayloadFormat.Json, "{\"id\":2,\"seq\":1}");
		OperationPayload otherSeq = new(PayloadFormat.Json, "{\"id\":1,\"seq\":2}");

		// Assert
		Assert.False(new CanonicalPayloadMatcher([]).Matches(recorded, otherId));
		Assert.False(new CanonicalPayloadMatcher(["seq"]).Matches(recorded, otherId));
		Assert.True(new CanonicalPayloadMatcher(["seq"]).Matches(recorded, otherSeq));
		Assert.Equal(["message-id", "id", "timestamp", "time"], CanonicalPayloadMatcher.DefaultVolatileNames);
	}

	/// <summary>A payload that is too long or nested too deep is refused instead of being parsed.</summary>
	[Fact]
	public void Matches_BeyondTheLimits_IsRefused()
	{
		// Arrange
		string deep = string.Concat(Enumerable.Repeat("<a>", 100)) + string.Concat(Enumerable.Repeat("</a>", 100));
		string huge = new('x', 2 * 1024 * 1024);

		// Assert
		Assert.False(_matcher.Matches(new OperationPayload(PayloadFormat.Xml, deep), new OperationPayload(PayloadFormat.Xml, deep + " ")));
		Assert.False(_matcher.Matches(new OperationPayload(PayloadFormat.Text, huge), new OperationPayload(PayloadFormat.Text, huge)));
		_ = Assert.Throws<ArgumentNullException>(static () => _matcher.Matches(null!, new OperationPayload(PayloadFormat.Text, "a")));
		_ = Assert.Throws<ArgumentNullException>(static () => _matcher.Matches(new OperationPayload(PayloadFormat.Text, "a"), null!));
	}
}
