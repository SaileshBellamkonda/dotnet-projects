// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the payload codec on valid documents: the media types (RFC 8040 section 5.2, RFC 8072 section 2), the JSON encoding of RFC 7951 and the XML encoding of RFC 7950.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfPayloadCodecTests
{
	private const int MAX = 1 << 20;

	private const string JSON_DOCUMENT = """{"ietf-interfaces:interfaces":{"interface":[{"name":"eth0","mtu":1500,"description":"é€𝄞","up":true,"tag":[null]}]}}""";

	private const string XML_DOCUMENT = """<interfaces xmlns="urn:ietf:params:xml:ns:yang:ietf-interfaces"><interface><name>eth0</name><description>é€𝄞</description></interface></interfaces>""";

	/// <summary>
	/// Verifies that a document of each encoding is written as UTF-8 and read back unchanged.
	/// </summary>
	/// <param name="encoding">The encoding.</param>
	/// <param name="content">The document.</param>
	[Theory]
	[InlineData(RestConfEncoding.Json, JSON_DOCUMENT)]
	[InlineData(RestConfEncoding.Xml, XML_DOCUMENT)]
	public void AValidDocument_RoundTrips(RestConfEncoding encoding, string content)
	{
		// Arrange
		RestConfPayload payload = new() { Encoding = encoding, Content = content };

		// Act
		ReadOnlyMemory<byte> bytes = RestConfPayloadCodec.Encode(payload, MAX);
		RestConfPayload read = RestConfPayloadCodec.Decode(bytes, RestConfMediaTypes.For(encoding), MAX);

		// Assert
		Assert.Equal(Encoding.UTF8.GetBytes(content), bytes.ToArray());
		Assert.Equal(payload, read);
	}

	/// <summary>
	/// Verifies that a byte order mark is dropped.
	/// </summary>
	[Fact]
	public void AByteOrderMark_IsDropped()
	{
		// Arrange
		byte[] body = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(XML_DOCUMENT)];

		// Act
		RestConfPayload read = RestConfPayloadCodec.Decode(body, "application/yang-data+xml", MAX);

		// Assert
		Assert.Equal(XML_DOCUMENT, read.Content);
	}

	/// <summary>
	/// Verifies the views that the rest of the package reads a payload with.
	/// </summary>
	[Fact]
	public void TheViews_GiveTheMembersAndElements()
	{
		// Act
		using System.Text.Json.JsonDocument json = RestConfPayloadCodec.ParseJson(new() { Encoding = RestConfEncoding.Json, Content = JSON_DOCUMENT });
		System.Xml.Linq.XElement xml = RestConfPayloadCodec.ParseXml(new() { Encoding = RestConfEncoding.Xml, Content = XML_DOCUMENT });

		// Assert
		Assert.Equal("eth0", json.RootElement.GetProperty("ietf-interfaces:interfaces").GetProperty("interface")[0].GetProperty("name").GetString());
		Assert.Equal("interfaces", xml.Name.LocalName);
		Assert.Equal("urn:ietf:params:xml:ns:yang:ietf-interfaces", xml.Name.NamespaceName);
	}

	/// <summary>
	/// Verifies the media types, and that <c>Accept</c> puts the preferred encoding first.
	/// </summary>
	[Fact]
	public void TheMediaTypes_AreThoseOfTheRfcs()
	{
		Assert.Equal("application/yang-data+json", RestConfMediaTypes.For(RestConfEncoding.Json));
		Assert.Equal("application/yang-data+xml", RestConfMediaTypes.For(RestConfEncoding.Xml));
		Assert.Equal("application/yang-patch+json", RestConfMediaTypes.PatchFor(RestConfEncoding.Json));
		Assert.Equal("application/yang-patch+xml", RestConfMediaTypes.PatchFor(RestConfEncoding.Xml));
		Assert.Equal("application/yang-data+json, application/yang-data+xml;q=0.9", RestConfMediaTypes.Accept(RestConfEncoding.Json));
		Assert.Equal("application/yang-data+xml, application/yang-data+json;q=0.9", RestConfMediaTypes.Accept(RestConfEncoding.Xml));
	}

	/// <summary>
	/// Verifies that the type of a response is read without regard to case or parameters.
	/// </summary>
	/// <param name="contentType">The header value.</param>
	/// <param name="encoding">The expected encoding.</param>
	[Theory]
	[InlineData("application/yang-data+json", RestConfEncoding.Json)]
	[InlineData("Application/YANG-Data+JSON; charset=utf-8", RestConfEncoding.Json)]
	[InlineData(" application/yang-data+xml ;x=y", RestConfEncoding.Xml)]
	public void AnOfferedContentType_GivesItsEncoding(string contentType, RestConfEncoding encoding) => Assert.Equal(encoding, RestConfMediaTypes.EncodingOf(contentType));

	/// <summary>
	/// Verifies that any other type is a protocol error whose message does not repeat it.
	/// </summary>
	/// <param name="contentType">The header value.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("application/json")]
	[InlineData("text/html")]
	[InlineData("application/yang-patch+json")]
	[InlineData("application/yang-data+jsonx")]
	public void AnotherContentType_IsAProtocolError(string? contentType)
	{
		DeviceProtocolException refusal = Assert.Throws<DeviceProtocolException>(() => RestConfPayloadCodec.Decode("{}"u8.ToArray(), contentType, MAX));

		Assert.Equal("The response of the device has a content type that was not asked for.", refusal.Message);
	}

	/// <summary>
	/// Verifies that a body of the caller that is not a well-formed document of its encoding, or is over the limit, is refused before it is sent, without repeating it.
	/// </summary>
	/// <param name="encoding">The encoding.</param>
	/// <param name="content">The body.</param>
	[Theory]
	[InlineData(RestConfEncoding.Json, "canary")]
	[InlineData(RestConfEncoding.Json, "[\"canary\"]")]
	[InlineData(RestConfEncoding.Json, "{\"canary\":1,\"canary\":2}")]
	[InlineData(RestConfEncoding.Json, "{\"canary\":1,}")]
	[InlineData(RestConfEncoding.Json, "{/*canary*/}")]
	[InlineData(RestConfEncoding.Json, "{\"canary\":\"\\ud800\"}")]
	[InlineData(RestConfEncoding.Xml, "<canary/>")]
	[InlineData(RestConfEncoding.Xml, "<a xmlns=\"urn:x\">canary")]
	[InlineData(RestConfEncoding.Xml, "<a xmlns=\"urn:x\"/><canary xmlns=\"urn:x\"/>")]
	[InlineData(RestConfEncoding.Xml, "<canary xmlns=\"urn:ietf:params:xml:ns:yang:ietf-restconf\"/>")]
	[InlineData((RestConfEncoding)7, "{\"canary\":1}")]
	public void Encode_RefusesAMalformedBody(RestConfEncoding encoding, string content)
	{
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => RestConfPayloadCodec.Encode(new() { Encoding = encoding, Content = content }, MAX));

		Assert.DoesNotContain("canary", refusal.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a body of the caller is bounded, and that a lone surrogate, which has no UTF-8 form, is refused.
	/// </summary>
	[Fact]
	public void Encode_RefusesABodyOverTheLimit_OrThatIsNoText()
	{
		_ = Assert.Throws<ArgumentException>(static () => RestConfPayloadCodec.Encode(new() { Encoding = RestConfEncoding.Json, Content = "{\"a\":1}" }, 6));
		_ = Assert.Throws<ArgumentException>(static () => RestConfPayloadCodec.Encode(new() { Encoding = RestConfEncoding.Json, Content = "{\"a\":\"" + '\ud800' + "\"}" }, MAX));
	}

	/// <summary>
	/// Verifies that the elements of the <c>ietf-restconf</c> namespace that a server answers with are read.
	/// </summary>
	/// <param name="name">The name of the element.</param>
	[Theory]
	[InlineData("data")]
	[InlineData("restconf")]
	[InlineData("errors")]
	[InlineData("yang-library-version")]
	public void TheElementsOfTheRestConfModule_AreRead(string name) =>
		Assert.NotNull(RestConfPayloadCodec.Decode(Encoding.UTF8.GetBytes($"<{name} xmlns=\"urn:ietf:params:xml:ns:yang:ietf-restconf\"/>"), "application/yang-data+xml", MAX));
}
