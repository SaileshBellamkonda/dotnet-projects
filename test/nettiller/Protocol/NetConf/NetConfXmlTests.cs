// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the XML layer on well-formed messages (RFC 6241 sections 3 and 4).
/// </summary>
public sealed class NetConfXmlTests
{
	private const int LIMIT = 100_000;

	private static XElement Parse(byte[] message) => NetConfXml.Read(message, LIMIT, static reader => XElement.Load(reader));

	private static XNamespace Base => "urn:ietf:params:xml:ns:netconf:base:1.0";

	/// <summary>Section 8.1: a hello lists its capabilities in the base namespace and has no XML declaration or byte order mark.</summary>
	[Fact]
	public void Hello_ListsTheCapabilities()
	{
		byte[] message = NetConfXmlWriterFactory.Hello(["urn:ietf:params:netconf:base:1.1", "urn:ietf:params:netconf:base:1.0"]);

		Assert.Equal((byte)'<', message[0]);
		Assert.Equal((byte)'h', message[1]);
		XElement hello = Parse(message);
		Assert.Equal(Base + "hello", hello.Name);
		Assert.Equal(["urn:ietf:params:netconf:base:1.1", "urn:ietf:params:netconf:base:1.0"], hello.Element(Base + "capabilities")!.Elements(Base + "capability").Select(static capability => capability.Value));
		Assert.Null(hello.Element(Base + "session-id"));
	}

	/// <summary>Section 4.1: an rpc carries its message-id, escaped, around one operation.</summary>
	[Fact]
	public void Rpc_WrapsTheOperation_WithAnAttributeSafeMessageId()
	{
		const string ID = "1\" x=\"<&>";

		XElement rpc = Parse(NetConfXmlWriterFactory.Rpc(ID, static writer => writer.WriteElementString("get", "urn:ietf:params:xml:ns:netconf:base:1.0", null)));

		Assert.Equal(Base + "rpc", rpc.Name);
		Assert.Equal(ID, rpc.Attribute("message-id")!.Value);
		Assert.Single(rpc.Attributes(), static attribute => !attribute.IsNamespaceDeclaration);
		Assert.Equal(Base + "get", Assert.Single(rpc.Elements()).Name);
	}

	/// <summary>The message-id is at most 4095 characters (appendix B) and not empty.</summary>
	/// <param name="length">The length.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(4096)]
	public void Rpc_RefusesAMessageIdOutOfRange(int length) =>
		_ = Assert.ThrowsAny<ArgumentException>(() => NetConfXmlWriterFactory.Rpc(new string('1', length), static _ => { }));

	/// <summary>The payload of a caller keeps its namespaces, a missing one included.</summary>
	/// <param name="payload">The payload.</param>
	/// <param name="name">The expanded name it has in the message.</param>
	[Theory]
	[InlineData("<config xmlns=\"urn:example\"><a>é</a></config>", "{urn:example}config")]
	[InlineData("<p:config xmlns:p=\"urn:example\"><!-- note --><p:a>é</p:a></p:config>", "{urn:example}config")]
	[InlineData("<config><a>é</a></config>", "config")]
	public void WritePayload_CopiesTheElementWithItsNamespaces(string payload, string name)
	{
		XElement rpc = Parse(NetConfXmlWriterFactory.Rpc("7", writer => NetConfXmlWriterFactory.WritePayload(writer, payload, LIMIT)));

		XElement copied = Assert.Single(rpc.Elements());
		Assert.Equal(XName.Get(name), copied.Name);
		Assert.Equal("é", copied.Value);
	}

	/// <summary>A byte order mark before a document is accepted.</summary>
	[Fact]
	public void Read_AcceptsAByteOrderMark() => Assert.Equal("a", Parse([0xEF, 0xBB, 0xBF, .. "<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>"u8]).Name.LocalName);
}
