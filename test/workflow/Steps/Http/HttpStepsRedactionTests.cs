// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers that a secret of the connection, sent back by the service, never leaves <c>Http/Send</c>.</summary>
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

	private void AssertNotLogged(string secret) => Assert.DoesNotContain(_logs, entry => entry.Contains(secret, StringComparison.Ordinal));

	private ServiceProvider Host(string address, string token, int? maxInlineBytes = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = address,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "Bearer",
			["Connections:crm:Auth:Token"] = token,
		}).Build();
		ServiceCollection services = new();
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(_logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddHttpSteps("api");
		if (maxInlineBytes is int limit)
		{
			services.Configure<HttpStepOptions>("api", options => options.MaxInlineBytes = limit);
		}

		return services.BuildServiceProvider();
	}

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
