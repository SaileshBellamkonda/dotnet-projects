// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace GoldBull.Workflow.Api;

/// <summary>
/// What the webhook route refuses before anything is started: an unverified sender, another hub, a body over the limit or
/// not JSON, and a sender that keeps failing. The statuses are the documented ones of the route.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookStartRouteTests
{
	private const string BODY = """{"action":"opened"}""";

	private static Dictionary<string, string?> GitHub(params (string Key, string Value)[] more)
	{
		Dictionary<string, string?> hooks = new() { ["ci:Scheme"] = "GitHub" };
		foreach ((string key, string value) in more)
		{
			hooks[key] = value;
		}

		return hooks;
	}

	[Fact]
	public async Task Delivery_Verified_IsAccepted_AlsoWhereTheFallbackPolicyNeedsAUser()
	{
		using WebhookTestHost host = new(
			GitHub(),
			secured: true,
			services: static services => services.AddAuthorization(static options => options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", BODY);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal(1, host.Starts);
	}

	/// <summary>Authorization is disabled here, which never switches the signature check off.</summary>
	[Fact]
	public async Task Delivery_UnsignedOrWrong_IsRefused_AlsoWithoutAuthorization()
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage unsigned = await host.SendAsync("ci", new StringContent(BODY, Encoding.UTF8, "application/json"));
		using HttpResponseMessage wrong = await host.SendAsync("ci", new StringContent(BODY + " ", Encoding.UTF8, "application/json"), headers: [("X-Hub-Signature-256", WebhookTestHost.GitHubSignature(BODY))]);

		Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
		Assert.Equal(0, host.Starts);
	}

	/// <summary>An unknown hook and a hook asked for under another hub answer exactly as a wrong signature does.</summary>
	[Fact]
	public async Task Delivery_ToAnUnknownHookOrHub_AnswersAsAWrongSignature()
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage wrong = await host.SendAsync("ci", new StringContent(BODY, Encoding.UTF8, "application/json"));
		using HttpResponseMessage unknown = await host.SendGitHubAsync("nothing", BODY);
		using HttpResponseMessage otherHub = await host.SendGitHubAsync("ci", BODY, hub: "other");
		using HttpResponseMessage noHub = await host.SendGitHubAsync("ci", BODY, hub: "missing");

		string expected = await Detail(wrong);
		foreach (HttpResponseMessage response in (HttpResponseMessage[])[unknown, otherHub, noHub])
		{
			Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
			Assert.Equal(expected, await Detail(response));
		}

		Assert.Equal(0, host.Starts);

		static async Task<string> Detail(HttpResponseMessage response)
		{
			using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			return $"{problem.RootElement.GetProperty("title")}|{problem.RootElement.TryGetProperty("detail", out _)}";
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Delivery_AboveTheLimit_Answers413(bool chunked)
	{
		using WebhookTestHost host = new(GitHub(("ci:MaxBodyBytes", "32")));
		string body = $$"""{"text":"{{new string('a', 40)}}"}""";

		HttpContent content = chunked
			? new StreamContent(new UnseekableStream(Encoding.UTF8.GetBytes(body)))
			: new StringContent(body, Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await host.SendAsync("ci", content, headers: [("X-Hub-Signature-256", WebhookTestHost.GitHubSignature(body))]);

		Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
		Assert.Equal(0, host.Starts);
	}

	[Theory]
	[InlineData("not json")]
	[InlineData("payload=%7B%7D")]
	[InlineData("""{"a":1,"a":2}""")]
	[InlineData("""{"a":1}{}""")]
	public async Task Delivery_ThatIsNotJson_Answers415(string body)
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", body);

		Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
		Assert.Equal(0, host.Starts);
	}

	/// <summary>The event and the relay wrap the body, so a body near the engine's 64 levels is refused and one below it is served.</summary>
	/// <param name="depth">The levels of the body.</param>
	/// <param name="expected">The answer.</param>
	[Theory]
	[InlineData(60, HttpStatusCode.Accepted)]
	[InlineData(61, HttpStatusCode.UnsupportedMediaType)]
	public async Task Delivery_NestedTooDeeply_Answers415(int depth, HttpStatusCode expected)
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", new string('[', depth) + new string(']', depth));

		Assert.Equal(expected, response.StatusCode);
	}

	[Fact]
	public async Task Delivery_WithAnEmptyBody_IsAccepted()
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", string.Empty);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
	}

	/// <summary>
	/// Failures of an address are counted per hook: further refused deliveries of that hook answer 429, another hook does not. A
	/// delivery that verifies is served all the same, so bad requests from a shared address cannot shut out the real sender.
	/// </summary>
	[Fact]
	public async Task Failures_ThrottleOnlyRefusedDeliveriesOfTheHookAndAddress()
	{
		using WebhookTestHost host = new(
			GitHub(("cd:Scheme", "GitHub")),
			new Dictionary<string, string?> { ["WorkflowApi:Authentication:ApiKeyFailureThrottle:MaxFailuresPerAddress"] = "2" });

		for (int attempt = 0; attempt < 2; attempt++)
		{
			using HttpResponseMessage failed = await host.SendAsync("ci", new StringContent(BODY, Encoding.UTF8, "application/json"));
			Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
		}

		using HttpResponseMessage blocked = await host.SendAsync("CI", new StringContent(BODY, Encoding.UTF8, "application/json"));
		using HttpResponseMessage valid = await host.SendGitHubAsync("ci", BODY);
		using HttpResponseMessage other = await host.SendAsync("cd", new StringContent(BODY, Encoding.UTF8, "application/json"));

		Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
		Assert.NotNull(blocked.Headers.RetryAfter);
		Assert.Equal(HttpStatusCode.Accepted, valid.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);

		host.Time.Advance(TimeSpan.FromMinutes(2));
		using HttpResponseMessage later = await host.SendAsync("ci", new StringContent(BODY, Encoding.UTF8, "application/json"));
		Assert.Equal(HttpStatusCode.Unauthorized, later.StatusCode);
	}

	/// <summary>A token is checked before the body is read, so a wrong one is refused also for a body over the limit.</summary>
	[Fact]
	public async Task TokenHook_ChecksTheTokenFirst_AndNeedsHttps()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?> { ["alerts:Scheme"] = "Bearer", ["alerts:MaxBodyBytes"] = "32" });
		StringContent Large() => new(new string('a', 64), Encoding.UTF8, "application/json");
		StringContent Small() => new("""{"a":1}""", Encoding.UTF8, "application/json");

		using HttpResponseMessage wrong = await host.SendAsync("alerts", Large(), headers: [("Authorization", "Bearer wrong")]);
		using HttpResponseMessage plain = await host.SendAsync("alerts", Small(), headers: [("Authorization", "Bearer " + WebhookTestHost.SECRET)], scheme: "http");
		using HttpResponseMessage right = await host.SendAsync("alerts", Small(), headers: [("Authorization", "Bearer " + WebhookTestHost.SECRET)]);

		Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, plain.StatusCode);
		Assert.Equal(HttpStatusCode.Accepted, right.StatusCode);
		Assert.Equal(1, host.Starts);
	}

	[Fact]
	public async Task HostWithHooksAndNoConnectionServices_FailsAtStart_AlsoWhenItDoesNotMapThem()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
		builder.WebHost.UseTestServer();
		WorkflowApiOptions options = new()
		{
			TaskHubs = new Dictionary<string, TaskHubOptions> { ["default"] = new() },
			Webhooks = new Dictionary<string, WorkflowWebhookOptions>
			{
				["ci"] = new() { TaskHub = "default", Scheme = "GitHub", Secret = "secret:env:A", WorkflowName = "Order" },
			},
			Authentication = new() { DisableAuthorization = true },
		};
		builder.Services.AddWorkflowApi(options, builder.Environment);
		WebApplication app = builder.Build();
		await using ConfiguredAsyncDisposable disposal = app.ConfigureAwait(true);

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => app.StartAsync(TestContext.Current.CancellationToken));

		Assert.Contains("connection services", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>A body whose length is not known up front, so it is sent chunked.</summary>
	private sealed class UnseekableStream(byte[] content) : MemoryStream(content)
	{
		public override bool CanSeek => false;
	}
}
