// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental payload redaction

using System.Text;
using System.Text.Json;
using System.Xml.Linq;

using GoldBull.NetTiller.Core.Telemetry;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Tests of <see cref="NameBasedPayloadRedactor"/>: what is masked by name and by registered value in each format, and that a payload that cannot be redacted is withheld.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NameBasedPayloadRedactorTests
{
	private const string SECRET = "Zq9-hunter2-Xv";

	private static readonly PayloadRedactionContext _context = new("echo", "get", IsRequest: false);

	private static NameBasedPayloadRedactor Create(params string[] registered) => new(new PayloadRedactionOptions(), new SecretMasker(registered));

	private static string Redact(PayloadFormat format, string content, params string[] registered)
	{
		OperationPayload result = Create(registered).Redact(new OperationPayload(format, content), _context);
		Assert.False(result.IsWithheld);
		Assert.Equal(format, result.Format);
		return result.Content;
	}

	/// <summary>
	/// Verifies that the text of an element with a listed name is masked at any depth, whatever its namespace prefix and letter case, and that other text stays.
	/// </summary>
	[Theory]
	[InlineData("<config><system><password>{0}</password><name>r1</name></system></config>")]
	[InlineData("<n:config xmlns:n=\"urn:x\"><n:PassWord>{0}</n:PassWord><name>r1</name></n:config>")]
	[InlineData("<config><community><entry><value>{0}</value></entry></community><name>r1</name></config>")]
	[InlineData("<config><secret><![CDATA[{0}]]></secret><name>r1</name></config>")]
	[InlineData("<config><Private_Key>{0}<x/>{0}</Private_Key><name>r1</name></config>")]
	[InlineData("<config><privateKey>{0}</privateKey><name>r1</name></config>")]
	public void Xml_ElementWithAListedName_IsMasked(string template)
	{
		string result = Redact(PayloadFormat.Xml, string.Format(System.Globalization.CultureInfo.InvariantCulture, template, SECRET));

		Assert.DoesNotContain(SECRET, result, StringComparison.Ordinal);
		Assert.Contains(SecretMasker.MASK, result, StringComparison.Ordinal);
		Assert.Contains("r1", result, StringComparison.Ordinal);
		_ = XDocument.Parse(result);
	}

	/// <summary>
	/// Verifies that an attribute with a listed name is masked, and every attribute of an element with a listed name.
	/// </summary>
	[Fact]
	public void Xml_Attributes_AreMasked()
	{
		string result = Redact(PayloadFormat.Xml, $"<a xmlns:p=\"urn:p\" p:token=\"{SECRET}\" keep=\"k\"><password value=\"{SECRET}\"/></a>");

		Assert.DoesNotContain(SECRET, result, StringComparison.Ordinal);
		Assert.Contains("keep=\"k\"", result, StringComparison.Ordinal);
		Assert.Contains("urn:p", result, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a registered value is found in element text that is split by a comment, a CDATA section or an entity, in an attribute, and that comments and processing instructions are dropped.
	/// </summary>
	[Fact]
	public void Xml_RegisteredValue_IsMaskedWhereverItStands()
	{
		string result = Redact(PayloadFormat.Xml, "<a b=\"x&amp;yz-secret\"><!-- x&amp;yz-secret --><?pi x&amp;yz-secret?><c>x<!-- c -->&amp;<![CDATA[yz-sec]]>ret</c></a>", "x&yz-secret");

		Assert.DoesNotContain("yz-sec", result, StringComparison.Ordinal);
		XDocument document = XDocument.Parse(result);
		Assert.Equal(SecretMasker.MASK, document.Root!.Element("c")!.Value);
		Assert.Equal(SecretMasker.MASK, document.Root.Attribute("b")!.Value);
	}

	/// <summary>
	/// Verifies that a JSON property with a listed name is masked at any depth and in arrays, whatever the kind of its value, its letter case and its module prefix.
	/// </summary>
	[Theory]
	[InlineData("""{"password":"{0}","name":"r1"}""")]
	[InlineData("""{"a":{"b":[{"Secret":"{0}"},{"name":"r1"}]}}""")]
	[InlineData("""{"ietf-system:password":"{0}","name":"r1"}""")]
	[InlineData("""{"community":["{0}","{0}"],"name":"r1"}""")]
	[InlineData("""{"token":{"value":"{0}","deep":[[{"x":"{0}"}]]},"name":"r1"}""")]
	[InlineData("""{"auth_key":"{0}","preSharedKey":"{0}","name":"r1"}""")]
	public void Json_PropertyWithAListedName_IsMasked(string template)
	{
		ArgumentNullException.ThrowIfNull(template);

		string result = Redact(PayloadFormat.Json, template.Replace("{0}", SECRET, StringComparison.Ordinal));

		Assert.DoesNotContain(SECRET, result, StringComparison.Ordinal);
		Assert.Contains("r1", result, StringComparison.Ordinal);
		using JsonDocument document = JsonDocument.Parse(result);
	}

	/// <summary>
	/// Verifies that a registered value is masked in a string, escaped or not, in a property name and in a number, and that the other values keep their kind.
	/// </summary>
	[Fact]
	public void Json_RegisteredValue_IsMaskedInValuesNamesAndNumbers()
	{
		string result = Redact(PayloadFormat.Json, """{"a":"pa\u0022ss-word","pa\"ss-word":1,"n":987654,"keep":[1.5,true,false,null]}""", "pa\"ss-word", "987654");

		Assert.DoesNotContain("ss-word", result, StringComparison.Ordinal);
		Assert.DoesNotContain("987654", result, StringComparison.Ordinal);
		using JsonDocument document = JsonDocument.Parse(result);
		Assert.Equal("[1.5,true,false,null]", document.RootElement.GetProperty("keep").GetRawText());
	}

	/// <summary>
	/// Verifies that a text payload gets the masker only, with a value that a secrets contributor registered.
	/// </summary>
	[Fact]
	public void Text_GetsTheMaskerOnly()
	{
		SecretMasker masker = SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new Contributor()]);
		NameBasedPayloadRedactor redactor = new(new PayloadRedactionOptions(), masker);

		OperationPayload result = redactor.Redact(new OperationPayload(PayloadFormat.Text, $"password plain {SECRET}"), _context);

		Assert.StartsWith("password plain ", result.Content, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, result.Content, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the configured names replace the defaults when the host clears them.
	/// </summary>
	[Fact]
	public void RedactedNames_AreTheOnesOfTheOptions()
	{
		PayloadRedactionOptions options = new();
		options.RedactedNames.Clear();
		options.RedactedNames.Add("serial");
		NameBasedPayloadRedactor redactor = new(options, SecretMasker.Empty);

		OperationPayload result = redactor.Redact(new OperationPayload(PayloadFormat.Json, """{"serial":"S1","password":"p"}"""), _context);

		Assert.DoesNotContain("S1", result.Content, StringComparison.Ordinal);
		Assert.Contains("\"p\"", result.Content, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a payload that is not valid in its format, or passes a bound, is withheld: the result holds a fixed text and the byte length and none of the input, and nothing throws.
	/// </summary>
	[Theory]
	[InlineData(PayloadFormat.Xml, "")]
	[InlineData(PayloadFormat.Xml, "<a><password>SECRET</a>")]
	[InlineData(PayloadFormat.Xml, "<a>SECRET</a><b/>")]
	[InlineData(PayloadFormat.Xml, "<a b=SECRET/>")]
	[InlineData(PayloadFormat.Xml, "<a>SECRET\u0001</a>")]
	[InlineData(PayloadFormat.Xml, "<!DOCTYPE a [<!ENTITY e \"SECRET\">]><a>&e;</a>")]
	[InlineData(PayloadFormat.Xml, "<!DOCTYPE a [<!ENTITY a \"SECRET\"><!ENTITY b \"&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;\">]><a>&c;</a>")]
	[InlineData(PayloadFormat.Xml, "<!DOCTYPE a SYSTEM \"file:///nonexistent/SECRET.dtd\"><a/>")]
	[InlineData(PayloadFormat.Xml, "<!DOCTYPE a [<!ENTITY x SYSTEM \"http://nonexistent.invalid/SECRET\">]><a>&x;</a>")]
	[InlineData(PayloadFormat.Json, "")]
	[InlineData(PayloadFormat.Json, "{\"password\":\"SECRET\"")]
	[InlineData(PayloadFormat.Json, "{\"a\":1} SECRET")]
	[InlineData(PayloadFormat.Json, "{\"a\":1}{\"a\":\"SECRET\"}")]
	[InlineData(PayloadFormat.Json, "{/*SECRET*/}")]
	[InlineData(PayloadFormat.Json, "{\"a\":\"SECRET\\ud800\"}")]
	[InlineData((PayloadFormat)99, "SECRET")]
	public void InvalidPayload_IsWithheld(PayloadFormat format, string content)
	{
		OperationPayload result = Create().Redact(new OperationPayload(format, content), _context);

		AssertWithheld(result, content);
	}

	/// <summary>
	/// Verifies that a lone surrogate, which is not valid text, withholds a JSON payload. It is not a theory row because the test runner would replace the character.
	/// </summary>
	[Fact]
	public void Json_WithALoneSurrogate_IsWithheld()
	{
		string content = "\"a" + '\ud800' + "\"";

		AssertWithheld(Create().Redact(new OperationPayload(PayloadFormat.Json, content), _context), content);
	}

	/// <summary>
	/// Verifies the bounds of nesting and of size: a payload at the bound is redacted and one past it is withheld.
	/// </summary>
	[Fact]
	public void Bounds_OfDepthAndSize_AreEnforced()
	{
		static string Xml(int depth) => string.Concat(Enumerable.Repeat("<a>", depth)) + string.Concat(Enumerable.Repeat("</a>", depth));
		static string Json(int depth) => new string('[', depth) + new string(']', depth);
		NameBasedPayloadRedactor redactor = Create();
		bool Withheld(PayloadFormat format, string content) => redactor.Redact(new OperationPayload(format, content), _context).IsWithheld;

		Assert.False(Withheld(PayloadFormat.Xml, Xml(64)));
		Assert.True(Withheld(PayloadFormat.Xml, Xml(65)));
		Assert.True(Withheld(PayloadFormat.Xml, "<password>" + Xml(64) + "</password>"));
		Assert.False(Withheld(PayloadFormat.Json, Json(64)));
		Assert.True(Withheld(PayloadFormat.Json, Json(65)));
		Assert.True(Withheld(PayloadFormat.Json, "{\"password\":" + Json(64) + "}"));
		Assert.False(Withheld(PayloadFormat.Text, new string('x', 1024 * 1024)));
		Assert.True(Withheld(PayloadFormat.Text, new string('x', (1024 * 1024) + 1)));
		Assert.True(Withheld(PayloadFormat.Xml, "<a>" + new string('x', 1024 * 1024) + "</a>"));
	}

	/// <summary>
	/// Verifies that one warning is written per protocol in the process, that it names the protocol and holds no payload text.
	/// </summary>
	[Fact]
	public void Failure_IsLoggedOncePerProtocol_WithoutPayloadText()
	{
		CapturingLogger logger = new();
		NameBasedPayloadRedactor redactor = new(new PayloadRedactionOptions(), SecretMasker.Empty, logger);
		NameBasedPayloadRedactor other = new(new PayloadRedactionOptions(), SecretMasker.Empty, logger);
		OperationPayload broken = new(PayloadFormat.Xml, $"<{SECRET}");

		_ = redactor.Redact(broken, new PayloadRedactionContext("warn-once", SECRET, IsRequest: true));
		_ = other.Redact(broken, new PayloadRedactionContext("warn-once", "get", IsRequest: false));

		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Equal(11030, entry.EventId.Id);
		Assert.Contains("warn-once", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a caller-made protocol text that is not a protocol key is not written to the log.
	/// </summary>
	[Fact]
	public void Failure_OfAnInvalidProtocolName_DoesNotLogTheName()
	{
		CapturingLogger logger = new();
		NameBasedPayloadRedactor redactor = new(new PayloadRedactionOptions(), SecretMasker.Empty, logger);

		_ = redactor.Redact(new OperationPayload(PayloadFormat.Xml, "<"), new PayloadRedactionContext(SECRET + " not a key", "get", IsRequest: true));

		Assert.DoesNotContain(SECRET, logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the text form of a payload never holds its content, because a payload can be printed before it is redacted.
	/// </summary>
	[Fact]
	public void Payload_ToString_HoldsNoContent() =>
		Assert.DoesNotContain(SECRET, new OperationPayload(PayloadFormat.Text, SECRET).ToString(), StringComparison.Ordinal);

	/// <summary>
	/// Verifies that the arguments are required and that a redactor handles every protocol unless it says otherwise.
	/// </summary>
	[Fact]
	public void Arguments_AreRequired_AndEveryProtocolIsHandled()
	{
		IPayloadRedactor redactor = Create();

		Assert.True(redactor.Handles("echo"));
		_ = Assert.Throws<ArgumentNullException>(() => redactor.Redact(null!, _context));
		_ = Assert.Throws<ArgumentNullException>(() => redactor.Redact(new OperationPayload(PayloadFormat.Text, "a"), null!));
		_ = Assert.Throws<ArgumentNullException>(() => new NameBasedPayloadRedactor(null!, SecretMasker.Empty));
		_ = Assert.Throws<ArgumentNullException>(() => new NameBasedPayloadRedactor(new PayloadRedactionOptions(), null!));
	}

	/// <summary>
	/// Verifies that white space that the document asks to keep stays, and that a payload without content is not an error.
	/// </summary>
	[Fact]
	public void PreservedWhiteSpace_AndMissingContent_AreKept()
	{
		Assert.Equal("<a xml:space=\"preserve\">  <b /> </a>", Redact(PayloadFormat.Xml, "<a xml:space=\"preserve\">  <b/> </a>"));
		Assert.Empty(Create().Redact(new OperationPayload(PayloadFormat.Text, null!), _context).Content);
		Assert.Contains("Length = 0", new OperationPayload(PayloadFormat.Text, null!).ToString(), StringComparison.Ordinal);
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => OperationPayload.Withheld(-1));
	}

	private static void AssertWithheld(OperationPayload result, string content)
	{
		Assert.True(result.IsWithheld);
		Assert.Equal(PayloadFormat.Text, result.Format);
		Assert.Equal($"[payload withheld: {Encoding.UTF8.GetByteCount(content)} bytes]", result.Content);
	}

	private sealed class Contributor : GoldBull.NetTiller.Core.Transport.ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => [SECRET];
	}
}
