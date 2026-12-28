// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers that a secret of the connection, sent back by the service, never leaves <c>Http/Send</c>, <c>Http/Download</c> or <c>Http/Upload</c>.</summary>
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
