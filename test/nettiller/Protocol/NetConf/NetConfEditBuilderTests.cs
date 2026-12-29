// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the <c>edit-config</c> request (RFC 6241 section 7.2).</summary>
public sealed class NetConfEditBuilderTests
{
	private const string BASE = "urn:ietf:params:xml:ns:netconf:base:1.0";

	private static XNamespace Base => BASE;

	private static XElement Build(NetConfEditRequest request)
	{
		NetConfEdit edit = NetConfEditBuilder.Prepare(request, 1 << 20);
		return XElement.Parse(Encoding.UTF8.GetString(NetConfXmlWriterFactory.Rpc("1", writer => NetConfEditBuilder.Write(writer, request, edit)))).Elements().Single();
	}

	/// <summary>The default request names only its target and configuration.</summary>
	[Fact]
	public void TheDefaultRequest()
	{
		XElement edit = Build(new() { ConfigXml = "<a xmlns=\"urn:example\"/>" });

		Assert.Equal(["target", "config"], edit.Elements().Select(static element => element.Name.LocalName));
		Assert.Equal("candidate", edit.Element(Base + "target")!.Elements().Single().Name.LocalName);
		Assert.Equal("{urn:example}a", edit.Element(Base + "config")!.Elements().Single().Name.ToString());
	}

	/// <summary>Every option in the strings of the RFC, in the order of its schema.</summary>
	[Fact]
	public void EveryOption_IsWritten()
	{
		XElement edit = Build(new()
		{
			ConfigXml = "<a xmlns=\"urn:example\"/>",
			Target = NetConfDatastore.Running,
			DefaultOperation = NetConfDefaultOperation.None,
			TestOption = NetConfTestOption.TestThenSet,
			ErrorOption = NetConfErrorOption.RollbackOnError,
		});

		Assert.Equal(["target", "default-operation", "test-option", "error-option", "config"], edit.Elements().Select(static element => element.Name.LocalName));
		Assert.Equal(["running", "none", "test-then-set", "rollback-on-error"], edit.Elements().Take(4).Select(static element => element.Value.Length > 0 ? element.Value : element.Elements().Single().Name.LocalName));
	}

	/// <summary>A <c>config</c> element of the caller is unwrapped, with its declarations; operation attributes and several subtrees are kept.</summary>
	[Fact]
	public void AConfigElement_IsUnwrapped()
	{
		NetConfEditRequest request = new()
		{
			ConfigXml = $"<config xmlns=\"{BASE}\" xmlns:nc=\"{BASE}\" xmlns:t=\"urn:t\"><a xmlns=\"urn:example\" nc:operation=\"replace\"><v>t:x</v></a><b xmlns=\"urn:example\" nc:operation=\"delete\"/></config>",
		};

		XElement config = Build(request).Element(Base + "config")!;

		Assert.Equal(["a", "b"], config.Elements().Select(static element => element.Name.LocalName));
		Assert.Equal("replace", config.Elements().First().Attribute(Base + "operation")!.Value);
		Assert.Equal("urn:t", config.Elements().First().GetNamespaceOfPrefix("t")!.NamespaceName);
		Assert.Equal(2, NetConfEditBuilder.Prepare(request, 1 << 20).Operations);
	}

	/// <summary>The names of the top elements, for the intent, and one operation when no node says one.</summary>
	[Fact]
	public void TheNamesAndTheCount()
	{
		NetConfEdit edit = NetConfEditBuilder.Prepare(new() { ConfigXml = "<config><a xmlns=\"urn:example\"/><b xmlns=\"urn:example\"/></config>" }, 1 << 20);

		Assert.Equal(["a", "b"], edit.Names);
		Assert.Equal(1, edit.Operations);
	}
}
