// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Xml.Linq;

using GoldBull.Workflow.Steps.Http.Internal;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers that a secret of the connection, sent back by the service, never leaves an <c>Http</c> connection step.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsRedactionTests
{
	// A slash and a quote are written escaped in JSON.
	private const string TOKEN = "zq9/se\"cret-value";

	private const string ESCAPED = "zq9\\/se\\\"cret-value";

	private const string PLAIN = "zq9secretvalue";

	private readonly ConcurrentQueue<string> _logs = new();

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("200 OK")]
	[InlineData("500 Internal Server Error")]
	public async Task ASecretInTheBodyOrAHeader_IsRedacted(string status)
	{
		using HttpStepsServer server = new(HttpStepsServer.Response(status, "text/plain", "you sent " + PLAIN, "X-Echo: got " + PLAIN));
		await using ServiceProvider services = Host(server.Address, PLAIN);

		HttpResultV1 result = await SendAsync(services, failOnError: false).ConfigureAwait(true);

		Assert.Equal("you sent [redacted]", result.Text);
		Assert.Equal("got [redacted]", result.Headers["X-Echo"]);
		AssertNotLogged(PLAIN);
	}

	[Fact]
	public async Task AnEscapedSecretInANameOrAValueOfAJsonAnswer_IsRedacted()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "application/json", "{\"" + ESCAPED + "\":[{\"v\":\"token " + ESCAPED + "\"}]}"));
		await using ServiceProvider services = Host(server.Address, TOKEN);

		HttpResultV1 result = await SendAsync(services, failOnError: false).ConfigureAwait(true);

		Assert.Equal("""{"[redacted]":[{"v":"token [redacted]"}]}""", result.Json!.ToJsonString());
		AssertNotLogged(TOKEN);
	}

	// A service can echo a secret that looks like a number or a Boolean without quotes, which is no string value of the JSON.
	[Theory]
	[InlineData("918273645546", "{\"n\":918273645546,\"m\":[1918273645546.5,7]}", "{\"n\":\"[redacted]\",\"m\":[\"1[redacted].5\",7]}")]
	[InlineData("true", "{\"a\":true,\"b\":false}", "{\"a\":\"[redacted]\",\"b\":false}")]
	public async Task ASecretSentBackAsANumberOrABoolean_IsRedacted(string token, string body, string expected)
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "application/json", body));
		await using ServiceProvider services = Host(server.Address, token);

		HttpResultV1 result = await SendAsync(services, failOnError: false).ConfigureAwait(true);

		Assert.Equal(expected, result.Json!.ToJsonString());
	}

	[Fact]
	public async Task AnErrorAnswerThatFailsTheStep_LeavesNoSecretInTheFailure()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("401 Unauthorized", "text/plain", PLAIN, "X-Echo: " + PLAIN));
		await using ServiceProvider services = Host(server.Address, PLAIN);

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(() => SendAsync(services, failOnError: true)).ConfigureAwait(true);

		Assert.DoesNotContain(PLAIN, failure.ToString(), StringComparison.Ordinal);
		AssertNotLogged(PLAIN);
	}

	// A body that is too large fails the step whole, so that no part of a secret that lies across the limit is kept.
	[Fact]
	public async Task ASecretAcrossTheInlineLimit_LeavesNoPartOfItBehind()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/plain", "aaaaaaaa" + PLAIN));
		await using ServiceProvider services = Host(server.Address, PLAIN, maxInlineBytes: 12);

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(() => SendAsync(services, failOnError: false)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, failure.Reason);
		Assert.DoesNotContain(PLAIN[..4], failure.ToString(), StringComparison.Ordinal);
		AssertNotLogged(PLAIN[..4]);
	}

	// The HTTP client quotes a header line it cannot read, which the service can fill with what it was sent.
	[Fact]
	public async Task AFailureOfTheTransport_IsLoggedRedacted_AndKeepsNoExceptionOfTheClient()
	{
		using HttpStepsServer server = new("HTTP/1.1 200 OK\r\nBad Header " + PLAIN + "\r\n\r\n");
		await using ServiceProvider services = Host(server.Address, PLAIN);

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(() => SendAsync(services, failOnError: true)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.Unreachable, failure.Reason);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain(PLAIN, failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(_logs, static entry => entry.Contains("[redacted]", StringComparison.Ordinal));
		AssertNotLogged(PLAIN);
	}

	[Fact]
	public async Task ASecretInTheHeadersOfADownload_IsRedacted()
	{
		using HttpStepsFiles files = new();
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/plain; note=" + PLAIN, "file " + PLAIN, "X-Echo: got " + PLAIN));
		await using ServiceProvider services = Host(server.Address, PLAIN, root: files.Root);
		string target = Path.Combine(files.Root, "file.txt");

		HttpDownloadResultV1 result = await HttpStepsPipeline.DownloadAsync(services, new HttpDownloadRequestV1("crm", string.Empty, target), Cancel).ConfigureAwait(true);

		Assert.Equal("got [redacted]", result.Headers["X-Echo"]);
		Assert.Equal("text/plain; note=[redacted]", result.ContentType);

		// The file is the service's content as it is.
		Assert.Equal("file " + PLAIN, await File.ReadAllTextAsync(target, Cancel).ConfigureAwait(true));
		AssertNotLogged(PLAIN);
	}

	[Theory]
	[InlineData("401 Unauthorized")]
	[InlineData("500 Internal Server Error")]
	public async Task AnErrorAnswerToADownloadOrAnUpload_LeavesNoSecretInTheFailure(string status)
	{
		using HttpStepsFiles files = new();
		using HttpStepsServer server = new(HttpStepsServer.Response(status, "text/plain", PLAIN, "X-Echo: " + PLAIN));
		await using ServiceProvider services = Host(server.Address, PLAIN, root: files.Root);
		string source = Path.Combine(files.Root, "source.txt");
		await File.WriteAllTextAsync(source, "content", Cancel).ConfigureAwait(true);

		ConnectionException download = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.DownloadAsync(services, new HttpDownloadRequestV1("crm", string.Empty, Path.Combine(files.Root, "file")), Cancel)).ConfigureAwait(true);
		ConnectionException upload = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.UploadAsync(services, new HttpUploadRequestV1("crm", string.Empty, source), Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain(PLAIN, download.ToString() + upload, StringComparison.Ordinal);
		AssertNotLogged(PLAIN);
	}

	[Fact]
	public async Task ASecretInTheAnswerToAnUpload_IsRedacted()
	{
		using HttpStepsFiles files = new();
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/plain", "you sent " + PLAIN, "X-Echo: got " + PLAIN));
		await using ServiceProvider services = Host(server.Address, PLAIN, root: files.Root);
		string source = Path.Combine(files.Root, "source.txt");
		await File.WriteAllTextAsync(source, "content", Cancel).ConfigureAwait(true);

		HttpResultV1 result = await HttpStepsPipeline.UploadAsync(services, new HttpUploadRequestV1("crm", string.Empty, source), Cancel).ConfigureAwait(true);

		Assert.Equal("you sent [redacted]", result.Text);
		Assert.Equal("got [redacted]", result.Headers["X-Echo"]);
		AssertNotLogged(PLAIN);
	}

	// The header line that cannot be read is quoted by the HTTP client, and a body that ends early fails while it is read.
	[Theory]
	[InlineData("HTTP/1.1 200 OK\r\nBad Header " + PLAIN + "\r\n\r\n")]
	[InlineData("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n" + PLAIN + "\r\n")]
	public async Task AFailureOfTheTransportOfADownload_IsLoggedRedacted_AndKeepsNoExceptionOfTheClient(string response)
	{
		using HttpStepsFiles files = new();
		using HttpStepsServer server = new(response);
		await using ServiceProvider services = Host(server.Address, PLAIN, root: files.Root);

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.DownloadAsync(services, new HttpDownloadRequestV1("crm", string.Empty, Path.Combine(files.Root, "file")), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.Unreachable, failure.Reason);
		Assert.Null(failure.InnerException);
		Assert.Contains(_logs, static entry => entry.Contains("Http/Download", StringComparison.Ordinal));
		AssertNotLogged(PLAIN);
	}

	[Fact]
	public async Task AFailureOfTheTransportOfAnUpload_IsLoggedRedacted_AndKeepsNoExceptionOfTheClient()
	{
		using HttpStepsFiles files = new();
		using HttpStepsServer server = new("HTTP/1.1 200 OK\r\nBad Header " + PLAIN + "\r\n\r\n");
		await using ServiceProvider services = Host(server.Address, PLAIN, root: files.Root);
		string source = Path.Combine(files.Root, "source.txt");
		await File.WriteAllTextAsync(source, "content", Cancel).ConfigureAwait(true);

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.UploadAsync(services, new HttpUploadRequestV1("crm", string.Empty, source), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.Unreachable, failure.Reason);
		Assert.Null(failure.InnerException);
		Assert.Contains(_logs, static entry => entry.Contains("[redacted]", StringComparison.Ordinal));
		AssertNotLogged(PLAIN);
	}

	// The error messages, their extensions, the data and the headers are all text of the service. The token is written escaped, as JSON has it.
	[Fact]
	public async Task ASecretInAGraphQLErrorOrData_IsRedacted()
	{
		string body = "{\"data\":{\"echo\":\"" + ESCAPED + "\"},\"errors\":[{\"message\":\"bad token " + ESCAPED + "\",\"path\":[\"" + ESCAPED
			+ "\"],\"extensions\":{\"" + ESCAPED + "\":\"" + ESCAPED + "\"}}]}";
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "application/json", body));
		await using ServiceProvider services = Host(server.Address, TOKEN);

		HttpGraphQLResultV1 result = await HttpStepsPipeline.GraphQLAsync(
			services, new HttpGraphQLRequestV1("crm", "{ a }") { AllowErrors = true }, Cancel).ConfigureAwait(true);
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => HttpStepsPipeline.GraphQLAsync(services, new HttpGraphQLRequestV1("crm", "{ a }"), Cancel)).ConfigureAwait(true);

		Assert.Equal("""{"echo":"[redacted]"}""", result.Data!.ToJsonString());
		Assert.Equal("bad token [redacted]", result.Errors[0].Message);
		Assert.Equal("""["[redacted]"]""", result.Errors[0].Path!.ToJsonString());
		Assert.Equal("""{"[redacted]":"[redacted]"}""", result.Errors[0].Extensions!.ToJsonString());
		Assert.Contains("bad token [redacted]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		AssertNotLogged("zq9");
	}

	// The message is redacted before it is cut, so that the cut cannot keep half of a secret.
	[Fact]
	public async Task ASecretAcrossTheCutOfAGraphQLErrorMessage_LeavesNoPartOfItBehind()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response(
			"200 OK", "application/json", "{\"errors\":[{\"message\":\"" + new string('a', 495) + PLAIN + "\"}]}"));
		await using ServiceProvider services = Host(server.Address, PLAIN);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => HttpStepsPipeline.GraphQLAsync(services, new HttpGraphQLRequestV1("crm", "{ a }"), Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain(PLAIN[..4], failure.ToString(), StringComparison.Ordinal);
	}

	// XML can write a secret with character references or split it with CDATA, which a search of the raw reply would not find.
	[Theory]
	[InlineData("zq9secret&#x76;alue")]
	[InlineData("zq9<![CDATA[secret]]>value")]
	[InlineData("zq9<!-- -->secretvalue")]
	public async Task ASecretInASoapFault_IsRedacted(string written)
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("500 Internal Server Error", "text/xml", Fault(
			$"<faultcode>{written}</faultcode><faultstring>token {written}</faultstring><faultactor>{written}</faultactor>"
			+ $"<detail><d a=\"{PLAIN}\">{written}</d></detail>"), "X-Echo: " + PLAIN));
		await using ServiceProvider services = Host(server.Address, PLAIN);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => HttpStepsPipeline.SoapAsync(services, new HttpSoapRequestV1("crm", "soap", "<a/>"), Cancel)).ConfigureAwait(true);
		HttpSoapResultV1 result = await HttpStepsPipeline.SoapAsync(
			services, new HttpSoapRequestV1("crm", "soap", "<a/>") { FailOnError = false }, Cancel).ConfigureAwait(true);

		Assert.Contains("token [redacted]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal("[redacted]", result.Fault!.Code);
		Assert.Equal("token [redacted]", result.Fault.Reason);
		Assert.Equal("[redacted]", result.Fault.Role);
		Assert.Equal("<d a=\"[redacted]\">[redacted]</d>", result.Fault.Detail);
		Assert.Equal("[redacted]", result.Headers["X-Echo"]);
		AssertNotLogged("zq9");
	}

	// The value of a fault element joins the text around its child elements, so a secret can be whole only after the join.
	[Theory]
	[InlineData("<faultcode>zq9<b/>secretvalue</faultcode><faultstring>token zq9secret<b/>value</faultstring><faultactor>zq9<b>secret</b>value</faultactor>")]
	[InlineData("<s:Code><s:Value>zq9<b/>secretvalue</s:Value></s:Code><s:Reason><s:Text>token zq9secret<b/>value</s:Text></s:Reason>"
		+ "<s:Role>zq9<b>secret</b>value</s:Role>", "http://www.w3.org/2003/05/soap-envelope")]
	public async Task ASecretSplitByChildElementsOfASoapFault_IsRedacted(string content, string envelope = "http://schemas.xmlsoap.org/soap/envelope/")
	{
		using HttpStepsServer server = new(HttpStepsServer.Response(
			"500 Internal Server Error", "text/xml", $"<s:Envelope xmlns:s=\"{envelope}\"><s:Body><s:Fault>{content}</s:Fault></s:Body></s:Envelope>"));
		await using ServiceProvider services = Host(server.Address, PLAIN);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => HttpStepsPipeline.SoapAsync(services, new HttpSoapRequestV1("crm", "soap", "<a/>"), Cancel)).ConfigureAwait(true);
		HttpSoapResultV1 result = await HttpStepsPipeline.SoapAsync(
			services, new HttpSoapRequestV1("crm", "soap", "<a/>") { FailOnError = false }, Cancel).ConfigureAwait(true);

		Assert.Equal(new HttpSoapFaultV1("[redacted]", "token [redacted]", "[redacted]"), result.Fault);
		Assert.Contains("token [redacted]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		AssertNotLogged("zq9");
	}

	// A name or a namespace that many elements use is searched once, so that the work stays in proportion to the reply.
	[Fact]
	public void NamespacesThatManyElementsShare_AreNotSearchedForEachOfThem()
	{
		string first = "urn:" + new string('a', 10_000);
		string second = "urn:" + new string('b', 10_000);
		string xml = Envelope($"<r xmlns=\"{first}\" xmlns:q=\"{second}\">{string.Concat(Enumerable.Repeat("<c d=\"\"/><q:c q:d=\"\"/>", 500))}</r>");
		XElement reply = SoapEnvelope.Read(Encoding.UTF8.GetBytes(xml), charset: null)!;
		CountingRedaction redaction = new();

		Assert.True(SoapEnvelope.TryRedact(reply, redaction));

		Assert.InRange(redaction.Characters, first.Length + second.Length, 2L * xml.Length);
	}

	[Fact]
	public async Task AnEscapedSecretInASoapBody_IsRedacted()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/xml", Envelope("<a b=\"zq9&lt;se&amp;ret\">is zq9&lt;se&amp;ret</a>")));
		await using ServiceProvider services = Host(server.Address, "zq9<se&ret");

		HttpSoapResultV1 result = await HttpStepsPipeline.SoapAsync(services, new HttpSoapRequestV1("crm", "soap", "<a/>"), Cancel).ConfigureAwait(true);

		Assert.Equal("<a b=\"[redacted]\">is [redacted]</a>", result.Body);
	}

	// The namespace of the envelope is the standard's, so a secret that is a word of it does not stop every reply.
	[Fact]
	public async Task ASecretThatIsAWordOfTheEnvelopeNamespace_DoesNotRefuseTheReply()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/xml", Envelope("<a>is xmlsoap</a>")));
		await using ServiceProvider services = Host(server.Address, "xmlsoap");

		HttpSoapResultV1 result = await HttpStepsPipeline.SoapAsync(services, new HttpSoapRequestV1("crm", "soap", "<a/>"), Cancel).ConfigureAwait(true);

		Assert.Equal("<a>is [redacted]</a>", result.Body);
	}

	// A name cannot hold the replacement, so a reply that quotes a secret in one is not returned.
	[Theory]
	[InlineData("<zq9secretvalue/>")]
	[InlineData("<a zq9secretvalue=\"1\"/>")]
	[InlineData("<a xmlns=\"urn:zq9secretvalue\"/>")]
	[InlineData("<zq9secretvalue:a xmlns:zq9secretvalue=\"urn:x\"/>")]
	public async Task ASecretInANameOfASoapReply_FailsTheStep(string element)
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/xml", Envelope(element)));
		await using ServiceProvider services = Host(server.Address, PLAIN);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => HttpStepsPipeline.SoapAsync(services, new HttpSoapRequestV1("crm", "soap", "<a/>"), Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain(PLAIN, failure.ToString(), StringComparison.Ordinal);
		AssertNotLogged(PLAIN);
	}

	[Theory]
	[InlineData("HTTP/1.1 200 OK\r\nBad Header " + PLAIN + "\r\n\r\n")]
	[InlineData("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n" + PLAIN + "\r\n")]
	public async Task AFailureOfTheTransportOfAGraphQLOrSoapCall_IsLoggedRedacted(string response)
	{
		using HttpStepsServer server = new(response);
		await using ServiceProvider services = Host(server.Address, PLAIN);

		ConnectionException graphQL = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.GraphQLAsync(services, new HttpGraphQLRequestV1("crm", "{ a }"), Cancel)).ConfigureAwait(true);
		ConnectionException soap = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.SoapAsync(services, new HttpSoapRequestV1("crm", "soap", "<a/>"), Cancel)).ConfigureAwait(true);

		Assert.Null(graphQL.InnerException);
		Assert.Null(soap.InnerException);
		Assert.Contains(_logs, static entry => entry.Contains("Http/GraphQL", StringComparison.Ordinal));
		Assert.Contains(_logs, static entry => entry.Contains("Http/Soap", StringComparison.Ordinal));
		AssertNotLogged(PLAIN);
	}

	private static string Envelope(string body) => $"<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body>{body}</s:Body></s:Envelope>";

	private static string Fault(string content) => Envelope($"<s:Fault>{content}</s:Fault>");

	private void AssertNotLogged(string secret) => Assert.DoesNotContain(_logs, entry => entry.Contains(secret, StringComparison.Ordinal));

	private ServiceProvider Host(string address, string token, int? maxInlineBytes = null, string? root = null) => HttpStepsPipeline.Create(
		address,
		options =>
		{
			options.MaxInlineBytes = maxInlineBytes ?? options.MaxInlineBytes;
			if (root is not null)
			{
				options.AllowedRoots.Add(root);
			}
		},
		services => services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(_logs))),
		("Auth:Kind", "Bearer"),
		("Auth:Token", token));

	private static Task<HttpResultV1> SendAsync(ServiceProvider services, bool failOnError)
		=> services.GetRequiredKeyedService<IHttpSteps>("api").SendV1Async(
			new HttpSendRequestV1("crm", "GET", string.Empty) { FailOnError = failOnError },
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = "api/Http/Send" },
			Cancel);

	private sealed class CountingRedaction : IConnectionRedaction
	{
		public long Characters { get; private set; }

		public string Redact(string text)
		{
			Characters += text.Length;
			return text;
		}
	}

	private sealed class QueueLogger(ConcurrentQueue<string> entries) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> entries.Enqueue(formatter(state, exception) + exception);

		public void Dispose()
		{
		}
	}
}
