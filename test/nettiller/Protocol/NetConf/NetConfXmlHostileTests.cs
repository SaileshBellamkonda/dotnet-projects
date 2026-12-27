// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the XML layer on hostile documents: each limit fires, no document type or entity is processed (RFC 6241 section 3.2 forbids them), and no failure holds text of the input.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fixed seed makes a failure repeatable.")]
public sealed class NetConfXmlHostileTests
{
	private const int LIMIT = 64 * 1024 * 1024;

	private const string CANARY = "canary-secret";

	private static readonly Dictionary<string, Func<string>> _documents = new(StringComparer.Ordinal)
	{
		["billion laughs"] = static () => "<!DOCTYPE a [<!ENTITY b \"canary-secret\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;\">]><a>&c;</a>",
		["external entity"] = static () => "<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><a>&x;canary-secret</a>",
		["undeclared entity"] = static () => "<a>&canary-secret;</a>",
		["deep tree"] = static () => Repeat("<a>", 10_000) + CANARY + Repeat("</a>", 10_000),
		["many siblings"] = static () => "<canary-secret>" + Repeat("<a/>", 5_000_000) + "</canary-secret>",
		["attribute flood"] = static () => "<a " + string.Concat(Enumerable.Range(0, 1000).Select(static i => $"b{i}=\"canary-secret\" ")) + "/>",
		["namespace flood"] = static () => "<a " + string.Concat(Enumerable.Range(0, 1000).Select(static i => $"xmlns:p{i}=\"urn:canary-secret:{i}\" ")) + "/>",
		["two roots"] = static () => "<a/><canary-secret/>",
		["unclosed"] = static () => "<a><canary-secret>",
		["empty"] = static () => string.Empty,
		["text only"] = static () => CANARY,
	};

	public static TheoryData<string> Documents => [.. _documents.Keys];

	private static string Repeat(string text, int count) => new StringBuilder(text.Length * count).Insert(0, text, count).ToString();

	private static int Read(byte[] message, int limit = LIMIT) => NetConfXml.Read(message, limit, static _ => 0);

	/// <summary>Verifies that a hostile document is a protocol error with a fixed message.</summary>
	/// <param name="name">The document.</param>
	[Theory]
	[MemberData(nameof(Documents))]
	public void Read_OfAHostileDocument_IsAProtocolError(string name)
	{
		byte[] message = Encoding.UTF8.GetBytes(_documents[name]());

		DeviceProtocolException failure = Assert.Throws<DeviceProtocolException>(() => Read(message));

		Assert.DoesNotContain(CANARY, failure.ToString(), StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
	}

	/// <summary>Verifies that bytes that are no UTF-8 are refused.</summary>
	[Fact]
	public void Read_OfInvalidUtf8_IsAProtocolError() => _ = Assert.Throws<DeviceProtocolException>(() => Read([.. "<a>"u8, 0xC3, 0x28, .. "</a>"u8]));

	/// <summary>Verifies that a message over the limit is refused by its length, before it is parsed.</summary>
	[Fact]
	public void Read_OfAMessageOverTheLimit_IsRefused() => _ = Assert.Throws<DeviceOutputLimitExceededException>(() => Read(new byte[1001], limit: 1000));

	/// <summary>Verifies that a payload of a caller cannot close the envelope, add a sibling or carry an instruction or a document type.</summary>
	/// <param name="payload">The payload.</param>
	[Theory]
	[InlineData("<a/></rpc><rpc><canary-secret/>")]
	[InlineData("<a/><canary-secret/>")]
	[InlineData("</config></edit-config><canary-secret/>")]
	[InlineData("<a><?canary-secret ?></a>")]
	[InlineData("<?xml version=\"1.0\"?><canary-secret/>")]
	[InlineData("<!DOCTYPE a><canary-secret/>")]
	[InlineData("<a>]]></canary-secret>")]
	[InlineData("canary-secret")]
	[InlineData("<a>\u0001canary-secret</a>")]
	public void CheckPayload_RefusesWhatIsNotOneElement(string payload)
	{
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => NetConfXml.CheckPayload(payload, LIMIT));

		Assert.DoesNotContain(CANARY, failure.ToString(), StringComparison.Ordinal);
		_ = Assert.Throws<DeviceUnsupportedException>(() => NetConfXmlWriterFactory.Rpc("1", writer => NetConfXmlWriterFactory.WritePayload(writer, payload, LIMIT)));
	}

	/// <summary>Verifies that text which looks like markup stays text.</summary>
	[Fact]
	public void WritePayload_OfTextThatLooksLikeTheEnd_StaysInside()
	{
		byte[] message = NetConfXmlWriterFactory.Rpc("1", static writer => NetConfXmlWriterFactory.WritePayload(writer, "<a><![CDATA[</rpc>]]>&lt;/rpc&gt;</a>", LIMIT));

		Assert.Equal("</rpc></rpc>", NetConfXml.Read(message, LIMIT, static reader => XElement.Load(reader).Value));
	}

	/// <summary>Verifies that a payload over the limit is refused.</summary>
	[Fact]
	public void CheckPayload_OverTheLimit_IsRefused() => _ = Assert.Throws<DeviceUnsupportedException>(() => NetConfXml.CheckPayload("<a>" + new string('x', 100) + "</a>", 50));

	/// <summary>Verifies with 500 seeded mutations of a valid message that nothing but the documented failure comes out.</summary>
	[Fact]
	public void Read_OfMutatedDocuments_FailsOnlyAsDocumented()
	{
		Random random = new(6241);
		byte[] valid = [.. "<rpc-reply message-id=\"1\" xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><data><a b=\"c\">d&amp;e</a></data></rpc-reply>"u8];

		for (int round = 0; round < 500; round++)
		{
			byte[] mutated = [.. valid];
			for (int changes = random.Next(1, 6); changes > 0; changes--)
			{
				mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
			}

			Exception? failure = Record.Exception(() => NetConfXml.Read(mutated, LIMIT, static reader => XElement.Load(reader)));

			Assert.True(failure is null or DeviceProtocolException, $"Round {round}: {failure?.GetType().Name}");
		}
	}
}
