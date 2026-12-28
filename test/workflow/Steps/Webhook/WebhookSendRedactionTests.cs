// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>Covers that a secret of the connection, sent back by the receiver, never leaves <c>Webhook/Send</c>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WebhookSendRedactionTests
{
	private const string SIGNING = "zq9signingvalue";

	private const string TOKEN = "zq9tokenvalue";

	private readonly ConcurrentQueue<string> _logs = new();

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ASecretInAnAcceptedAnswer_IsNeitherReturnedNorLogged()
	{
		using WebhookStepsServer server = new(WebhookStepsServer.Response("200 OK", $"got {SIGNING} {TOKEN}", $"X-Echo: {SIGNING} {TOKEN}"));
		await using ServiceProvider services = Host(server.Address);

		WebhookSendResultV1 result = await SendAsync(services).ConfigureAwait(true);

		Assert.Equal(200, result.StatusCode);
		AssertHidden(JsonSerializer.Serialize(result));
		AssertNotLogged();
	}

	[Fact]
	public async Task ASecretInAnErrorAnswer_IsNotInTheFailureOrTheLog()
	{
		using WebhookStepsServer server = new(WebhookStepsServer.Response("500 Internal Server Error", $"got {SIGNING} {TOKEN}", $"X-Echo: {SIGNING} {TOKEN}"));
		await using ServiceProvider services = Host(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => SendAsync(services)).ConfigureAwait(true);

		AssertHidden(failure.ToString());
		AssertNotLogged();
	}

	// The HTTP client quotes a header line it cannot read, which the receiver can fill with what it was sent.
	[Theory]
	[InlineData(SIGNING)]
	[InlineData(TOKEN)]
	public async Task AFailureOfTheTransport_IsLoggedRedacted_AndKeepsNoExceptionOfTheClient(string echoed)
	{
		using WebhookStepsServer server = new($"HTTP/1.1 200 OK\r\nBad Header {echoed}\r\n\r\n");
		await using ServiceProvider services = Host(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => SendAsync(services)).ConfigureAwait(true);

		ConnectionException inner = Assert.IsType<ConnectionException>(failure.InnerException);
		Assert.Equal(ConnectionFailureReason.Unreachable, inner.Reason);
		Assert.Null(inner.InnerException);
		AssertHidden(failure.ToString());
		Assert.Contains(_logs, static entry => entry.Contains("[redacted]", StringComparison.Ordinal));
		AssertNotLogged();
	}

	private static void AssertHidden(string text)
	{
		Assert.DoesNotContain(SIGNING, text, StringComparison.Ordinal);
		Assert.DoesNotContain(TOKEN, text, StringComparison.Ordinal);
	}

	private void AssertNotLogged()
	{
		foreach (string entry in _logs)
		{
			AssertHidden(entry);
		}
	}

	private ServiceProvider Host(string address)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Keys:signing"] = SIGNING,
			["Keys:token"] = TOKEN,
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = address,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "Bearer",
			["Connections:crm:Auth:Token"] = "secret:config:Keys:token",
			["Connections:crm:SigningSecret"] = "secret:config:Keys:signing",
		}).Build();
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(configuration);
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(_logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddWebhookSteps();
		return services.BuildServiceProvider();
	}

	private static Task<WebhookSendResultV1> SendAsync(ServiceProvider services)
		=> services.GetRequiredService<IWebhookSteps>().SendV1Async(
			new WebhookSendRequestV1("crm", "hooks", new JsonObject { ["id"] = 1 }, "msg_1", Signing: WebhookSigning.GitHub),
			new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = WebhookStepsHost.STEP_NAME },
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
