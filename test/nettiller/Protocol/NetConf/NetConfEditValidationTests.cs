// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests that a configuration which is not acceptable is refused before it can reach a device.</summary>
public sealed class NetConfEditValidationTests
{
	private const string NC = "xmlns:nc=\"urn:ietf:params:xml:ns:netconf:base:1.0\"";

	/// <summary>Malformed, hostile and out-of-rule payloads.</summary>
	/// <param name="xml">The payload.</param>
	[Theory]
	[InlineData("")]
	[InlineData("text")]
	[InlineData("<a xmlns=\"urn:e\">")]
	[InlineData("<a/>")]
	[InlineData("<config><a/></config>")]
	[InlineData("<config/>")]
	[InlineData("<a xmlns=\"urn:e\"/></w><w>")]
	[InlineData("</config></edit-config><edit-config><config>")]
	[InlineData("<!DOCTYPE a [<!ENTITY e \"x\">]><a xmlns=\"urn:e\">&e;</a>")]
	[InlineData("<a xmlns=\"urn:e\">&undefined;</a>")]
	[InlineData("<a xmlns=\"urn:e\"><![CDATA[x]]>]]></a>")]
	[InlineData("<?pi x?><a xmlns=\"urn:e\"/>")]
	[InlineData("<edit-config xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"/>")]
	[InlineData("<a xmlns=\"urn:e\"><kill-session xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"/></a>")]
	[InlineData("<a xmlns=\"urn:e\" operation=\"delete\"/>")]
	[InlineData("<a xmlns=\"urn:e\" " + NC + " nc:operation=\"none\"/>")]
	[InlineData("<a xmlns=\"urn:e\" " + NC + " nc:operation=\"purge\"/>")]
	public void AnUnacceptablePayload_IsRefused(string xml)
	{
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => NetConfEditBuilder.Prepare(new() { ConfigXml = xml }, 1 << 20));

		Assert.DoesNotContain("urn:e", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>The size is bounded, startup is no target of an edit, and an option outside its enumeration is refused.</summary>
	[Fact]
	public void TheLimitsOfTheRequest()
	{
		const string XML = "<a xmlns=\"urn:e\"/>";

		_ = Assert.Throws<DeviceUnsupportedException>(() => NetConfEditBuilder.Prepare(new() { ConfigXml = XML }, 10));
		_ = Assert.Throws<DeviceUnsupportedException>(() => NetConfEditBuilder.Prepare(new() { ConfigXml = XML, Target = NetConfDatastore.Startup }, 1000));
		_ = Assert.Throws<DeviceUnsupportedException>(() => NetConfEditBuilder.Prepare(new() { ConfigXml = XML, DefaultOperation = (NetConfDefaultOperation)9 }, 1000));
		_ = Assert.Throws<DeviceUnsupportedException>(() => NetConfEditBuilder.Prepare(new() { ConfigXml = XML, TestOption = (NetConfTestOption)9 }, 1000));
		_ = Assert.Throws<DeviceUnsupportedException>(() => NetConfEditBuilder.Prepare(new() { ConfigXml = XML, ErrorOption = (NetConfErrorOption)9 }, 1000));
	}
}
