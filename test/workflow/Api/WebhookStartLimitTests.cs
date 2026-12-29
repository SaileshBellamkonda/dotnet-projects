// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Api.Webhooks;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Api;

/// <summary>
/// What a delivery may cost before it is verified, what a sender's retry does and what an operator is told about a secret
/// that is too short.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookStartLimitTests
{
	private static Dictionary<string, string?> GitHub(params (string Key, string Value)[] more)
	{
		Dictionary<string, string?> hooks = new() { ["ci:Scheme"] = "GitHub" };
		foreach ((string key, string value) in more)
		{
			hooks[key] = value;
		}

		return hooks;
	}

	private static StringContent EmptyObject() => new("{}", Encoding.UTF8, "application/json");

	private static StringContent Json(int length) => new($$"""{"a":"{{new string('a', length - 8)}}"}""", Encoding.UTF8, "application/json");

	/// <summary>The secret of this hook cannot be read, so an answer of 500 shows that it was asked for.</summary>
	[Fact]
	public async Task Delivery_WithHeadersThatCannotVerify_ReadsNeitherSecretNorBody()
	{
		using WebhookTestHost host = new(GitHub(("ci:Secret", "secret:env:GOLDBULL_UNSET_TEST_SECRET"), ("ci:MaxBodyBytes", "32")));

		using HttpResponseMessage none = await host.SendAsync("ci", Json(64));
		using HttpResponseMessage misshapen = await host.SendAsync("ci", Json(64), headers: [("X-Hub-Signature-256", "sha1=abc")]);
		using HttpResponseMessage shaped = await host.SendGitHubAsync("ci", "{}");

		Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, misshapen.StatusCode);
		Assert.Equal(HttpStatusCode.InternalServerError, shaped.StatusCode);
	}

	[Fact]
	public async Task Delivery_WithAStaleTime_IsRefusedBeforeItsBodyIsRead()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?> { ["chat:Scheme"] = "Slack", ["chat:MaxBodyBytes"] = "32" });
		host.Time.Advance(TimeSpan.FromDays(10));

		using HttpResponseMessage response = await host.SendAsync(
			"chat", Json(64), headers: [("X-Slack-Request-Timestamp", "1"), ("X-Slack-Signature", "v0=" + new string('0', 64))]);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	/// <summary>The bytes of deliveries that are not verified yet share one budget, which is given back once they are judged.</summary>
	[Fact]
	public async Task Deliveries_AboveTheBudgetForUnverifiedBytes_Answer503()
	{
		using WebhookTestHost host = new(
			GitHub(("alerts:Scheme", "Bearer")),
			services: static services => services.AddSingleton(new WebhookReadLimits(100, TimeSpan.FromSeconds(30))));
		string small = $$"""{"a":"{{new string('a', 52)}}"}""";
		string other = $$"""{"a":"{{new string('b', 52)}}"}""";

		using HttpResponseMessage large = await host.SendAsync("ci", Json(200), headers: [("X-Hub-Signature-256", WebhookTestHost.GitHubSignature("{}"))]);
		using HttpResponseMessage first = await host.SendGitHubAsync("ci", small);
		using HttpResponseMessage second = await host.SendGitHubAsync("ci", other);
		using HttpResponseMessage token = await host.SendAsync("alerts", Json(200), headers: [("Authorization", "Bearer " + WebhookTestHost.SECRET)]);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, large.StatusCode);
		Assert.NotNull(large.Headers.RetryAfter);
		Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
		Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
		Assert.Equal(HttpStatusCode.Accepted, token.StatusCode);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The request is awaited before the content goes out of scope.")]
	public async Task Delivery_WhoseBodyDoesNotArriveInTime_Answers408()
	{
		using WebhookTestHost host = new(GitHub());
		using StallingContent content = new();

		Task<HttpResponseMessage> sending = host.SendAsync("ci", content, headers: [("X-Hub-Signature-256", WebhookTestHost.GitHubSignature("{}"))]);
		for (int attempt = 0; attempt < 500 && !sending.IsCompleted; attempt++)
		{
			host.Time.Advance(TimeSpan.FromSeconds(31));
			await Task.Delay(20, TestContext.Current.CancellationToken);
		}

		bool answered = sending.IsCompleted;
		content.Finish();
		using HttpResponseMessage response = await sending.ConfigureAwait(true);

		Assert.True(answered, "The body was waited for without end.");
		Assert.Equal(HttpStatusCode.RequestTimeout, response.StatusCode);
		Assert.Equal(0, host.Starts);
	}

	/// <summary>A retry of a Standard Webhooks message repeats its identifier and body and is signed with the time of the retry.</summary>
	[Fact]
	public async Task Retry_OfAStandardWebhooksMessage_StartsNothingAgain()
	{
		byte[] key = Encoding.UTF8.GetBytes("a-standard-webhooks-key-of-24b");
		using WebhookTestHost host = new(
			new Dictionary<string, string?> { ["events:Scheme"] = "StandardWebhooks" },
			new Dictionary<string, string?> { ["Test:HookSecret"] = "whsec_" + Convert.ToBase64String(key) });

		using HttpResponseMessage first = await Send(host, key, 0);
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot>(StringComparer.Ordinal)
		{
			[host.Client.LastStart!.Value.InstanceId] = RunFixtures.Snapshot(WorkflowStatus.Running, host.Client.LastStart!.Value.InstanceId),
		};
		host.Time.Advance(TimeSpan.FromSeconds(60));
		using HttpResponseMessage retry = await Send(host, key, 60);

		Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
		Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
		Assert.Equal(1, host.Starts);

		static Task<HttpResponseMessage> Send(WebhookTestHost host, byte[] key, long time)
		{
			const string BODY = """{"type":"user.created"}""";
			string signature = Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"msg_1.{time.ToString(CultureInfo.InvariantCulture)}.{BODY}")));
			return host.SendAsync(
				"events",
				new StringContent(BODY, Encoding.UTF8, "application/json"),
				headers: [("webhook-id", "msg_1"), ("webhook-timestamp", time.ToString(CultureInfo.InvariantCulture)), ("webhook-signature", "v1," + signature)]);
		}
	}

	/// <summary>The operator is told once, by the name of the hook and never with the secret.</summary>
	[Fact]
	public async Task SecretThatIsTooShort_RefusesAndIsLoggedOnce()
	{
		const string SHORT = "short-secret";
		using CapturedLog log = new();
		using WebhookTestHost host = new(
			GitHub(),
			new Dictionary<string, string?> { ["Test:HookSecret"] = SHORT },
			services: services => services.AddSingleton<ILoggerProvider>(log));
		string signature = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SHORT), "{}"u8));

		using HttpResponseMessage first = await host.SendAsync("ci", EmptyObject(), headers: [("X-Hub-Signature-256", signature)]);
		using HttpResponseMessage second = await host.SendAsync("ci", EmptyObject(), headers: [("X-Hub-Signature-256", signature)]);

		Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);

		string warning = Assert.Single(log.Messages, static message => message.Contains("too short", StringComparison.Ordinal));
		Assert.Contains("'ci'", warning, StringComparison.Ordinal);
		Assert.DoesNotContain(SHORT, warning, StringComparison.Ordinal);
	}

	/// <summary>A body that sends one byte and then nothing until the test ends it.</summary>
	private sealed class StallingContent : HttpContent
	{
		private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void Finish() => _finished.TrySetResult();

		protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
		{
			await stream.WriteAsync("{"u8.ToArray()).ConfigureAwait(false);
			await stream.FlushAsync().ConfigureAwait(false);
			await _finished.Task.ConfigureAwait(false);
		}

		protected override bool TryComputeLength(out long length)
		{
			length = 0;
			return false;
		}
	}

	private sealed class CapturedLog : ILoggerProvider, ILogger
	{
		private readonly ConcurrentQueue<string> _messages = new();

		public IReadOnlyCollection<string> Messages => _messages;

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> _messages.Enqueue(formatter(state, exception));

		public void Dispose()
		{
		}
	}
}
