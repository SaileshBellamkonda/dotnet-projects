// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the check of a filter and of how it is written (RFC 6241 sections 6 and 8.9).</summary>
public sealed class NetConfFilterTests
{
	private static string Written(NetConfFilter filter) => Encoding.UTF8.GetString(NetConfXmlWriterFactory.Rpc("1", filter.Write));

	/// <summary>A subtree filter goes inside a filter element of type subtree; an unqualified element stays unqualified (section 6.2.1).</summary>
	[Fact]
	public void Subtree_IsWrapped()
	{
		XElement filter = XElement.Parse(Written(new() { Subtree = "<a xmlns=\"urn:example\"/><b/>" })).Elements().Single();

		Assert.Equal(("filter", "subtree"), (filter.Name.LocalName, filter.Attribute("type")!.Value));
		Assert.Equal(["{urn:example}a", "b"], filter.Elements().Select(static element => element.Name.ToString()));
	}

	/// <summary>An XPath filter carries the declarations of its prefixes and its expression.</summary>
	[Fact]
	public void XPath_IsWrittenWithItsNamespaces()
	{
		XElement filter = XElement.Parse(Written(new() { XPath = "/t:a[t:b='<\">']", Namespaces = new Dictionary<string, string> { ["t"] = "urn:example" } })).Elements().Single();

		Assert.Equal("xpath", filter.Attribute("type")!.Value);
		Assert.Equal("/t:a[t:b='<\">']", filter.Attribute("select")!.Value);
		Assert.Equal("urn:example", filter.GetNamespaceOfPrefix("t")!.NamespaceName);
	}

	/// <summary>A filter that is not one of the two, or is not acceptable, is refused before anything is sent.</summary>
	/// <param name="subtree">The subtree.</param>
	/// <param name="xpath">The expression.</param>
	/// <param name="prefix">A prefix to declare.</param>
	[Theory]
	[InlineData(null, null, null)]
	[InlineData("<a/>", "/a", null)]
	[InlineData("<a>", null, null)]
	[InlineData("</filter><filter>", null, null)]
	[InlineData("<!DOCTYPE a><a/>", null, null)]
	[InlineData("<?pi ?><a/>", null, null)]
	[InlineData("text", null, null)]
	[InlineData(null, "", null)]
	[InlineData(null, "/a\u0001", null)]
	[InlineData(null, "/a", "xmlns")]
	[InlineData(null, "/a", "a b")]
	public void AnUnacceptableFilter_IsRefused(string? subtree, string? xpath, string? prefix)
	{
		NetConfFilter filter = new()
		{
			Subtree = subtree,
			XPath = xpath,
			Namespaces = prefix is null ? new Dictionary<string, string>() : new Dictionary<string, string> { [prefix] = "urn:example" },
		};

		_ = Assert.Throws<DeviceUnsupportedException>(() => filter.Validate(1 << 20));
	}

	/// <summary>The text of a filter is bounded.</summary>
	[Fact]
	public void ALongFilter_IsRefused()
	{
		_ = Assert.Throws<DeviceUnsupportedException>(() => new NetConfFilter { Subtree = $"<a>{new string('x', 2000)}</a>" }.Validate(1000));
		_ = Assert.Throws<DeviceUnsupportedException>(() => new NetConfFilter { XPath = "/" + new string('a', 5000) }.Validate(1 << 20));
	}
}
