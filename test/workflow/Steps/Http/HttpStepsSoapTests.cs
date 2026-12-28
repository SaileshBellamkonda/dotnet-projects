// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Covers <c>Http/Soap</c>. Envelopes, content types, the action and the fault elements follow SOAP 1.1 (W3C note of 2000) and SOAP 1.2 part 1 and 2.
/// The hostile documents are the usual ones: a document type definition with an external entity, text that closes the body early and deep nesting.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsSoapTests
{
	private const string SOAP11 = "http://schemas.xmlsoap.org/soap/envelope/";

	private const string SOAP12 = "http://www.w3.org/2003/05/soap-envelope";

	private const string CALL = "<m:Get xmlns:m=\"urn:orders\"><m:Id>42</m:Id></m:Get>";

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("urn:orders/get", "\"urn:orders/get\"")]
	[InlineData(null, "\"\"")]
	public async Task ASoap11Call_SendsAnEnvelope_WithTheActionHeader(string? action, string header)
	{
		using HttpStepsHost host = new() { Respond = static () => Reply(SOAP11, "<r:Got xmlns:r=\"urn:orders\">ok</r:Got>") };

		_ = await host.SoapAsync(
			new HttpSoapRequestV1("crm", "soap", CALL, action, SoapHeader: "<s:Session xmlns:s=\"urn:session\">7</s:Session>"), Cancel).ConfigureAwait(true);

		(HttpRequestMessage request, string? body) = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, request.Method);
		Assert.Equal(HttpStepsHost.BASE_ADDRESS + "soap", request.RequestUri!.AbsoluteUri);
		Assert.Equal("text/xml; charset=utf-8", request.Content!.Headers.ContentType!.ToString());
		Assert.Equal(header, Assert.Single(request.Headers.NonValidated["SOAPAction"]));
		XElement envelope = XDocument.Parse(body!).Root!;
		Assert.Equal(XName.Get("Envelope", SOAP11), envelope.Name);
		Assert.Equal([XName.Get("Header", SOAP11), XName.Get("Body", SOAP11)], envelope.Elements().Select(static element => element.Name));
		Assert.Equal("7", envelope.Element(XName.Get("Header", SOAP11))!.Element(XName.Get("Session", "urn:session"))!.Value);
		XElement call = Assert.Single(envelope.Element(XName.Get("Body", SOAP11))!.Elements());
		Assert.Equal(XName.Get("Get", "urn:orders"), call.Name);
		Assert.Equal("42", call.Element(XName.Get("Id", "urn:orders"))!.Value);
	}

	[Theory]
	[InlineData("urn:orders/get", "application/soap+xml; charset=utf-8; action=\"urn:orders/get\"")]
	[InlineData(null, "application/soap+xml; charset=utf-8")]
	public async Task ASoap12Call_PutsTheActionIntoTheContentType(string? action, string contentType)
	{
		using HttpStepsHost host = new() { Respond = static () => Reply(SOAP12, string.Empty) };

		HttpSoapResultV1 result = await host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL, action, HttpSoapVersion.Soap12), Cancel).ConfigureAwait(true);

		(HttpRequestMessage request, string? body) = Assert.Single(host.Sent);
		Assert.Equal(contentType, request.Content!.Headers.ContentType!.ToString());
		Assert.False(request.Headers.Contains("SOAPAction"));
		XElement envelope = XDocument.Parse(body!).Root!;
		Assert.Equal(XName.Get("Envelope", SOAP12), envelope.Name);
		Assert.Equal(XName.Get("Body", SOAP12), Assert.Single(envelope.Elements()).Name);
		Assert.Null(result.Body);
		Assert.Null(result.Fault);
	}

	// The fragments are parsed on their own, so nothing in them can change the shape of the envelope.
	[Fact]
	public async Task SeveralElements_AndCharactersThatNeedEscaping_AreKept()
	{
		using HttpStepsHost host = new() { Respond = static () => Reply(SOAP11, string.Empty) };

		_ = await host.SoapAsync(
			new HttpSoapRequestV1("crm", "soap", "<?xml version=\"1.0\"?> <a>&lt;/soap:Body&gt; &amp;\r\n</a> <!-- note --> <b x=\"&quot;\"><![CDATA[<c/>]]></b>"), Cancel)
			.ConfigureAwait(true);

		XElement body = XDocument.Parse(host.Sent[0].Body!, LoadOptions.PreserveWhitespace).Root!.Element(XName.Get("Body", SOAP11))!;
		Assert.Equal(["a", "b"], body.Elements().Select(static element => element.Name.LocalName));
		Assert.Equal("</soap:Body> &\n", body.Element("a")!.Value);
		Assert.Equal("\"", body.Element("b")!.Attribute("x")!.Value);
		Assert.Equal("<c/>", body.Element("b")!.Value);
	}

	public static TheoryData<string> RefusedXml => new()
	{
		string.Empty,
		"  ",
		"plain text",
		"<a/>tail",
		"<a>",
		"<a/></soap:Body><soap:Body>",
		"<p:a/>",
		"<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><a>&x;</a>",
		"<a>&x;</a>",
		"<a>&#x1;</a>",
		string.Concat(Enumerable.Repeat("<a>", 65)) + string.Concat(Enumerable.Repeat("</a>", 65)),
	};

	[Theory]
	[MemberData(nameof(RefusedXml))]
	public async Task XmlThatCannotBeSent_IsRefused_AndNothingIsSent(string xml)
	{
		using HttpStepsHost host = new();

		StepFailureException asBody = await Assert.ThrowsAsync<StepFailureException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", xml), Cancel)).ConfigureAwait(true);
		StepFailureException asHeader = await Assert.ThrowsAsync<StepFailureException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL, SoapHeader: xml), Cancel)).ConfigureAwait(true);

		Assert.Contains("Body", asBody.Message, StringComparison.Ordinal);
		Assert.Contains("SoapHeader", asHeader.Message, StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task XmlAboveTheInlineLimit_IsRefused_AndNothingIsSent()
	{
		using HttpStepsHost host = new(static options => options.MaxInlineBytes = 64);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.SoapAsync(
			new HttpSoapRequestV1("crm", "soap", "<a>" + new string('x', 30) + "</a>", SoapHeader: "<b>" + new string('y', 30) + "</b>"), Cancel))
			.ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("a\"b", null, 0)]
	[InlineData("a\\b", null, 0)]
	[InlineData("a\r\nX-Other: 1", null, 0)]
	[InlineData("a\u00e9", null, 0)]
	[InlineData(null, "SOAPAction", 0)]
	[InlineData(null, "soapaction", 0)]
	[InlineData(null, "Authorization", 0)]
	[InlineData(null, null, 2)]
	public async Task ARequestThatCannotBeSent_IsRefused_AndNothingIsSent(string? action, string? header, int version)
	{
		using HttpStepsHost host = new();
		Dictionary<string, string>? headers = header is null ? null : new() { [header] = "x" };

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.SoapAsync(
			new HttpSoapRequestV1("crm", "soap", CALL, action, (HttpSoapVersion)version, Headers: headers), Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A prefix that the envelope declared can be used in a value, so the returned elements carry the declarations.
	[Fact]
	public async Task TheBodyOfAReply_IsReturnedWithItsNamespaces()
	{
		using HttpStepsHost host = new()
		{
			Respond = static () => Xml(
				$"<s:Envelope xmlns:s=\"{SOAP11}\" xmlns:x=\"urn:types\"><s:Header><h/></s:Header>"
				+ "<s:Body><r:Got xmlns:r=\"urn:orders\" type=\"x:Order\"><r:Total>12</r:Total></r:Got><more/></s:Body></s:Envelope>"),
		};

		HttpSoapResultV1 result = await host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL), Cancel).ConfigureAwait(true);

		Assert.Equal(200, result.StatusCode);
		Assert.Null(result.Fault);
		XElement got = XDocument.Parse("<all>" + result.Body + "</all>").Root!;
		Assert.Equal([XName.Get("Got", "urn:orders"), XName.Get("more")], got.Elements().Select(static element => element.Name));
		XElement order = got.Elements().First();
		Assert.Equal("12", order.Element(XName.Get("Total", "urn:orders"))!.Value);
		Assert.Equal("urn:types", order.GetNamespaceOfPrefix("x")!.NamespaceName);
	}

	[Theory]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.OK)]
	public async Task ASoap11Fault_FailsTheStep_WithItsCodeAndReason(HttpStatusCode status)
	{
		using HttpStepsHost host = new() { Respond = () => Reply(SOAP11, Fault11, status) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL), Cancel)).ConfigureAwait(true);

		Assert.Contains("soap:Server", failure.Message, StringComparison.Ordinal);
		Assert.Contains("the order is locked", failure.Message, StringComparison.Ordinal);
		Assert.Contains(((int)status).ToString(CultureInfo.InvariantCulture), failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("LOCK-7", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ASoap11Fault_IsReturned_WhenTheStepDoesNotFailOnError()
	{
		using HttpStepsHost host = new() { Respond = static () => Reply(SOAP11, Fault11, HttpStatusCode.InternalServerError) };

		HttpSoapResultV1 result = await host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL) { FailOnError = false }, Cancel).ConfigureAwait(true);

		Assert.Equal(500, result.StatusCode);
		Assert.Null(result.Body);
		Assert.Equal("soap:Server", result.Fault!.Code);
		Assert.Equal("the order is locked", result.Fault.Reason);
		Assert.Equal("urn:actor", result.Fault.Role);
		Assert.Equal("LOCK-7", XElement.Parse(result.Fault.Detail!).Value);
	}

	[Fact]
	public async Task ASoap12Fault_IsReadFromItsOwnElements()
	{
		const string FAULT = "<s:Fault><s:Code><s:Value>s:Sender</s:Value></s:Code><s:Reason><s:Text xml:lang=\"en\">bad id</s:Text></s:Reason>"
			+ "<s:Role>urn:role</s:Role><s:Detail><code>7</code></s:Detail></s:Fault>";
		using HttpStepsHost host = new() { Respond = static () => Reply(SOAP12, FAULT, HttpStatusCode.BadRequest) };

		HttpSoapResultV1 result = await host.SoapAsync(
			new HttpSoapRequestV1("crm", "soap", CALL, Version: HttpSoapVersion.Soap12) { FailOnError = false }, Cancel).ConfigureAwait(true);

		Assert.Equal(400, result.StatusCode);
		Assert.Equal(new HttpSoapFaultV1("s:Sender", "bad id", "urn:role", result.Fault!.Detail), result.Fault);
		Assert.Equal("7", XElement.Parse(result.Fault.Detail!).Value);
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError, ConnectionFailureReason.Rejected)]
	public async Task AnErrorAnswerThatIsNoFault_FailsWithTheStatusOnly(HttpStatusCode status, ConnectionFailureReason reason)
	{
		using HttpStepsHost host = new() { Respond = () => Xml("<html>who are you</html>", status) };

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL), Cancel)).ConfigureAwait(true);
		HttpSoapResultV1 result = await host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL) { FailOnError = false }, Cancel).ConfigureAwait(true);

		Assert.Equal(reason, failure.Reason);
		Assert.Equal((int)status, failure.StatusCode);
		Assert.DoesNotContain("who are you", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal((int)status, result.StatusCode);
		Assert.Null(result.Body);
		Assert.Null(result.Fault);
	}

	[Theory]
	[InlineData("done")]
	[InlineData("<html/>")]
	[InlineData("<Envelope><Body/></Envelope>")]
	[InlineData($"<s:Envelope xmlns:s=\"{SOAP11}\"/>")]
	[InlineData($"<!DOCTYPE s:Envelope [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><s:Envelope xmlns:s=\"{SOAP11}\"><s:Body><a>&x;</a></s:Body></s:Envelope>")]
	[InlineData($"<!DOCTYPE s:Envelope><s:Envelope xmlns:s=\"{SOAP11}\"><s:Body/></s:Envelope>")]
	public async Task AReplyThatIsNoSoapEnvelope_FailsTheStep(string body)
	{
		using HttpStepsHost host = new() { Respond = () => Xml(body) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL), Cancel)).ConfigureAwait(true);

		Assert.Contains("no SOAP envelope", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("root:", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ADeeplyNestedReply_FailsTheStep()
	{
		string deep = string.Concat(Enumerable.Repeat("<a>", 5000)) + string.Concat(Enumerable.Repeat("</a>", 5000));
		using HttpStepsHost host = new() { Respond = () => Reply(SOAP11, deep) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL), Cancel)).ConfigureAwait(true);

		Assert.Contains("no SOAP envelope", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(HttpStatusCode.Accepted)]
	[InlineData(HttpStatusCode.NoContent)]
	public async Task AnEmptySuccess_HasNoBody(HttpStatusCode status)
	{
		using HttpStepsHost host = new() { Respond = () => new HttpResponseMessage(status) };

		HttpSoapResultV1 result = await host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL), Cancel).ConfigureAwait(true);

		Assert.Equal((int)status, result.StatusCode);
		Assert.Null(result.Body);
		Assert.Null(result.Fault);
	}

	// The charset of the content type wins over the bytes, as RFC 7303 has it.
	[Theory]
	[InlineData("iso-8859-1", "text/xml; charset=iso-8859-1")]
	[InlineData("utf-16", "text/xml")]
	public async Task AReplyInAnotherEncoding_IsRead(string encoding, string contentType)
	{
		Encoding chosen = Encoding.GetEncoding(encoding);
		byte[] bytes = [.. chosen.Preamble, .. chosen.GetBytes($"<s:Envelope xmlns:s=\"{SOAP11}\"><s:Body><a>caf\u00e9</a></s:Body></s:Envelope>")];
		using HttpStepsHost host = new()
		{
			Respond = () =>
			{
				ByteArrayContent content = new(bytes);
				content.Headers.TryAddWithoutValidation("Content-Type", contentType);
				return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
			},
		};

		HttpSoapResultV1 result = await host.SoapAsync(new HttpSoapRequestV1("crm", "soap", CALL), Cancel).ConfigureAwait(true);

		Assert.Equal("caf\u00e9", XElement.Parse(result.Body!).Value);
	}

	[Fact]
	public async Task AReplyAboveTheInlineLimit_FailsTheStep()
	{
		using HttpStepsHost host = new(static options => options.MaxInlineBytes = 80)
		{
			Respond = static () => Reply(SOAP11, "<a>" + new string('x', 100) + "</a>"),
		};

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", "<a/>"), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, failure.Reason);
	}

	// Every element taken out of the envelope repeats the declarations around it, so a small reply can make a large result.
	public static TheoryData<string, string> RepliesThatGrow => new()
	{
		{ $"xmlns:x=\"urn:{new string('n', 500)}\"", string.Concat(Enumerable.Repeat("<a/>", 100)) },
		{ string.Concat(Enumerable.Range(0, 65).Select(static index => $"xmlns:x{index}=\"urn:{index}\" ")), "<a/>" },
		{ $"xmlns:x=\"urn:{new string('n', 500)}\"", "<s:Fault><faultcode>s:Server</faultcode><detail>" + string.Concat(Enumerable.Repeat("<a/>", 100)) + "</detail></s:Fault>" },
	};

	[Theory]
	[MemberData(nameof(RepliesThatGrow))]
	public async Task AReplyWhoseResultWouldPassTheInlineLimit_FailsTheStep(string declarations, string body)
	{
		using HttpStepsHost host = new(static options => options.MaxInlineBytes = 4096)
		{
			Respond = () => Xml($"<s:Envelope xmlns:s=\"{SOAP11}\" {declarations}><s:Body>{body}</s:Body></s:Envelope>"),
		};

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.SoapAsync(new HttpSoapRequestV1("crm", "soap", "<a/>") { FailOnError = false }, Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, failure.Reason);
	}

	[Fact]
	public async Task ACallThroughAGuardedConnection_IsRefused_AndNothingIsSent()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/xml", string.Empty));
		await using ServiceProvider services = HttpStepsPipeline.Create(
			server.Address, services: static collection => collection.AddSingleton(new GuardedConnectionType("http", ["Other/"])));

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.SoapAsync(services, new HttpSoapRequestV1("crm", "soap", CALL), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, failure.Reason);
		Assert.Equal(0, server.Requests);
	}

	private const string Fault11 =
		"<s:Fault><faultcode>soap:Server</faultcode><faultstring>the order is locked</faultstring><faultactor>urn:actor</faultactor>"
		+ "<detail><code>LOCK-7</code></detail></s:Fault>";

	private static HttpResponseMessage Reply(string envelope, string body, HttpStatusCode status = HttpStatusCode.OK)
		=> Xml($"<?xml version=\"1.0\" encoding=\"utf-8\"?><s:Envelope xmlns:s=\"{envelope}\"><s:Body>{body}</s:Body></s:Envelope>", status);

	private static HttpResponseMessage Xml(string body, HttpStatusCode status = HttpStatusCode.OK)
		=> new(status) { Content = new StringContent(body, Encoding.UTF8, "text/xml") };
}
