// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The demo's chat approval, which is off unless its settings are there. The demo runs on the in-memory store, and one
/// server on this machine stands in for Slack and Teams, so nothing leaves it and no test skips.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoChatTests
{
	private const string SIGNING_SECRET = "demo-signing-secret";

	private const string TEAM = "T0123456789";

	private const string CHANNEL = "C0123456789";

	private const string USER = "U0123456789";

	private const string TENANT = "11111111-1111-1111-1111-111111111111";

	private const string TEAMS_USER = "abcdefab-2222-2222-2222-222222222222";

	private static readonly DemoDatabaseSeams s_noDatabase = new(
		static _ => throw new InvalidOperationException("No container may be started."),
		static (_, _) => throw new InvalidOperationException("No database may be asked."));

	[Fact]
	public void Read_WithoutChatSettings_GivesNothing()
		=> Assert.Null(DemoChatOptions.Read(Configuration([])));

	[Fact]
	public void Read_WithTheSettingsOfAProvider_TakesThemAndItsDefaults()
	{
		DemoChatOptions options = DemoChatOptions.Read(Configuration(Settings("Slack", "TeamId", "Channel")))!;

		Assert.Null(options.Teams);
		Assert.Equal("slack", options.Slack!.Connection);
		Assert.Equal("http://localhost:5282", options.Url);
		Assert.Equal("sam", Assert.Single(options.Slack.Users).Value);
	}

	[Theory]
	[InlineData("Slack", "TeamId", "Channel", "Demo:Chat:Slack:TeamId")]
	[InlineData("Slack", "TeamId", "Channel", "Demo:Chat:Slack:Channel")]
	[InlineData("Slack", "TeamId", "Channel", "Demo:Chat:Slack:Users:" + USER)]
	[InlineData("Teams", "TenantId", "ConversationId", "Demo:Chat:Teams:TenantId")]
	[InlineData("Teams", "TenantId", "ConversationId", "Demo:Chat:Teams:ConversationId")]
	[InlineData("Teams", "TenantId", "ConversationId", "Demo:Chat:Teams:Users:" + TEAMS_USER)]
	public void Read_WithAProviderThatIsNotComplete_Refuses(string provider, string tenantKey, string destinationKey, string missing)
	{
		Dictionary<string, string?> settings = Settings(provider, tenantKey, destinationKey);
		Assert.True(settings.Remove(missing));

		DemoStartupException exception = Assert.Throws<DemoStartupException>(() => DemoChatOptions.Read(Configuration(settings)));

		Assert.Contains($"Demo:Chat:{provider}", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Read_WithABlankUserName_Refuses()
	{
		Dictionary<string, string?> settings = Settings("Slack", "TeamId", "Channel");
		settings["Demo:Chat:Slack:Users:" + USER] = " ";

		Assert.Throws<DemoStartupException>(() => DemoChatOptions.Read(Configuration(settings)));
	}

	[Fact]
	public void Read_WithAChatAddressOfAnotherMachine_Refuses()
	{
		Dictionary<string, string?> settings = Settings("Slack", "TeamId", "Channel");
		settings["Demo:Chat:Url"] = "http://0.0.0.0:5282";

		Assert.Throws<DemoStartupException>(() => DemoChatOptions.Read(Configuration(settings)));
	}

	[Theory]
	[InlineData("Demo:Api:Url")]
	[InlineData("Demo:Ui:Url")]
	public async Task BuildApiApp_WithTheChatAddressOnThePortOfAnotherAddress_Refuses(string key)
	{
		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(() => Program.BuildApiAppAsync(
			[
				"--environment=Development",
				$"--{DemoOptions.STORE_KEY}=InMemory",
				$"--{key}=http://localhost:5999",
				"--Demo:Chat:Url=http://127.0.0.1:5999",
				.. Arguments(Settings("Slack", "TeamId", "Channel")),
			],
			s_noDatabase,
			TestContext.Current.CancellationToken));

		Assert.Contains("Demo:Chat:Url", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Mapper_GivesAConfiguredUserAndNobodyElse()
	{
		Dictionary<string, string?> settings = Settings("Slack", "TeamId", "Channel");
		foreach ((string key, string? value) in Settings("Teams", "TenantId", "ConversationId"))
		{
			settings[key] = value;
		}

		DemoChatUserMapper mapper = new(DemoChatOptions.Read(Configuration(settings))!);

		ClaimsPrincipal slack = (await mapper.MapAsync(new(WorkflowChatProvider.Slack, TEAM, USER), DemoHubs.ORDERS, TestContext.Current.CancellationToken))!;
		Assert.True(slack.Identity!.IsAuthenticated);
		Assert.Equal("sam", slack.FindFirstValue("sub"));
		// The id of a Teams user is a GUID, which may come in either case.
		ClaimsPrincipal? teams = await mapper.MapAsync(
			new(WorkflowChatProvider.Teams, TENANT, TEAMS_USER.ToUpperInvariant()), DemoHubs.ORDERS, TestContext.Current.CancellationToken);
		Assert.Equal("kim", teams!.FindFirstValue("sub"));

		WorkflowChatIdentity[] others =
		[
			new(WorkflowChatProvider.Slack, TEAM, "U9999999999"),
			new(WorkflowChatProvider.Slack, TEAM, "u0123456789"),
			new(WorkflowChatProvider.Slack, "T9999999999", USER),
			new(WorkflowChatProvider.Slack, TENANT, TEAMS_USER),
			new(WorkflowChatProvider.Teams, TEAM, USER),
		];
		foreach (WorkflowChatIdentity other in others)
		{
			Assert.Null(await mapper.MapAsync(other, DemoHubs.ORDERS, TestContext.Current.CancellationToken));
		}
	}

	[Fact]
	public void Resolver_NamesAMappedChatUser_AndTheDemoUserForAnyoneElse()
	{
		DemoApprovalUserResolver resolver = new();
		ClaimsPrincipal mapped = new(new ClaimsIdentity([new Claim("sub", "sam")], DemoChatUserMapper.AUTHENTICATION_TYPE));
		ClaimsPrincipal other = new(new ClaimsIdentity([new Claim("sub", "somebody")], "Bearer"));

		Assert.Equal("sam", resolver.GetUserId(mapped));
		Assert.Equal(DemoApprovalUserResolver.USER_ID, resolver.GetUserId(other));
		Assert.Equal(DemoApprovalUserResolver.USER_ID, resolver.GetUserId(new ClaimsPrincipal(new ClaimsIdentity())));
	}

	[Fact]
	public async Task TheDemo_WithoutChatSettings_RegistersNothingForChat()
	{
		RunningDemo demo = await Program.StartAsync(
			DemoFixture.Arguments($"--{DemoOptions.STORE_KEY}=InMemory"), s_noDatabase, TestContext.Current.CancellationToken);
		await using (demo.ConfigureAwait(true))
		{
			Assert.Single(demo.Api.Urls);
			Assert.Null(demo.Api.Services.GetService<WorkflowChatApprovalOptions>());
			Assert.Null(demo.Api.Services.GetService<IConnectionSource>());
			using IServiceScope scope = demo.Api.Services.CreateScope();
			Assert.Null(scope.ServiceProvider.GetService<IWorkflowChatUserMapper>());

			using HttpClient http = new() { BaseAddress = demo.ApiAddress };
			using StringContent body = new("payload=%7B%7D", MediaTypeHeaderValue.Parse("application/x-www-form-urlencoded"));
			using HttpResponseMessage answer = await http.PostAsync(new Uri("v1/api/chat/slack", UriKind.Relative), body, TestContext.Current.CancellationToken);
			Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
		}
	}

	[Fact]
	public async Task TheDemo_WithChatSettings_PostsTheCardsAndTakesTheClickOfTheConfiguredUser()
	{
		FakeChatServices services = await FakeChatServices.StartAsync();
		await using (services.ConfigureAwait(true))
		{
			Dictionary<string, string?> settings = Settings("Slack", "TeamId", "Channel");
			foreach ((string key, string? value) in Settings("Teams", "TenantId", "ConversationId").Concat(Connections(services.Address)))
			{
				settings[key] = value;
			}

			settings["Demo:Chat:Url"] = "http://127.0.0.1:0";

			RunningDemo demo = await Program.StartAsync(
				DemoFixture.Arguments([$"--{DemoOptions.STORE_KEY}=InMemory", "--Demo:Seed=true", .. Arguments(settings)]),
				s_noDatabase,
				TestContext.Current.CancellationToken);
			await using (demo.ConfigureAwait(true))
			{
				// The seeded return waits for its approval, so each service gets its card.
				JsonNode card = JsonNode.Parse(await services.ReceivedAsync("/api/chat.postMessage"))!;
				Assert.Equal(CHANNEL, (string?)card["channel"]);
				await services.ReceivedAsync("/teams/v3/conversations/");
				string value = ButtonValue(card, WorkflowSlackCardIds.APPROVE_ACTION)!;

				using HttpClient chat = new() { BaseAddress = new Uri(demo.Api.Urls.Last()) };
				await AssertServesTheChatRoutesOnlyAsync(chat);

				using DemoHubDriver orders = new(demo, DemoHubs.ORDERS);
				using ApiResponse<WorkflowApprovalPageResponse> page = await orders.Approvals
					.ListApprovalsAsync(DemoHubs.ORDERS, instanceId: DemoSeeder.RETURN_TO_APPROVE, cancellationToken: TestContext.Current.CancellationToken);
				string approvalId = Assert.Single(page.Content!.Approvals).ApprovalId;

				using HttpResponseMessage stranger = await ClickAsync(chat, "U9999999999", value);
				Assert.Equal(HttpStatusCode.OK, stranger.StatusCode);
				Assert.Equal("Pending", (await ApprovalAsync(orders, approvalId)).Status);

				using HttpResponseMessage clicked = await ClickAsync(chat, USER, value);
				Assert.Equal(HttpStatusCode.OK, clicked.StatusCode);
				WorkflowApprovalResponse decided = await DecidedAsync(orders, approvalId);
				Assert.Equal("Approved", decided.Status);
				Assert.Equal("sam", decided.DecidedBy);
			}
		}
	}

	private static async Task AssertServesTheChatRoutesOnlyAsync(HttpClient chat)
	{
		using HttpResponseMessage health = await chat.GetAsync(new Uri("health", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.NotFound, health.StatusCode);
		using ApiResponse<WorkflowApprovalPageResponse> list = await WorkflowApiClientFactory.CreateApprovals(chat)
			.ListApprovalsAsync(DemoHubs.ORDERS, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);

		// The Teams route is there, and refuses a call without the token of the bot service.
		using StringContent activity = new("{}", MediaTypeHeaderValue.Parse("application/json"));
		using HttpResponseMessage teams = await chat
			.PostAsync(new Uri("v1/api/chat/teams", UriKind.Relative), activity, TestContext.Current.CancellationToken)
			.ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.Unauthorized, teams.StatusCode);
	}

	/// <summary>Sends what Slack sends when a user presses a button of the card, signed as Slack signs it.</summary>
	private static async Task<HttpResponseMessage> ClickAsync(HttpClient chat, string user, string value)
	{
		string payload = new JsonObject
		{
			["type"] = "block_actions",
			["user"] = new JsonObject { ["id"] = user, ["team_id"] = TEAM },
			["team"] = new JsonObject { ["id"] = TEAM },
			// Not an address of Slack, so no reply is sent to it.
			["response_url"] = "https://reply.invalid/",
			["actions"] = new JsonArray(new JsonObject
			{
				["type"] = "button",
				["block_id"] = WorkflowSlackCardIds.DECISION_BLOCK,
				["action_id"] = WorkflowSlackCardIds.APPROVE_ACTION,
				["value"] = value,
			}),
		}.ToJsonString();
		string body = "payload=" + WebUtility.UrlEncode(payload);
		string timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
		string signature = "v0=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SIGNING_SECRET), Encoding.UTF8.GetBytes($"v0:{timestamp}:{body}")));

		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("v1/api/chat/slack", UriKind.Relative))
		{
			Content = new StringContent(body, MediaTypeHeaderValue.Parse("application/x-www-form-urlencoded")),
		};
		request.Headers.Add("X-Slack-Request-Timestamp", timestamp);
		request.Headers.Add("X-Slack-Signature", signature);
		return await chat.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static string? ButtonValue(JsonNode? node, string actionId)
	{
		if (node is JsonObject member)
		{
			return (string?)member["action_id"] == actionId
				? (string?)member["value"]
				: member.Select(pair => ButtonValue(pair.Value, actionId)).FirstOrDefault(static found => found is not null);
		}

		return (node as JsonArray)?.Select(item => ButtonValue(item, actionId)).FirstOrDefault(static found => found is not null);
	}

	private static async Task<WorkflowApprovalResponse> ApprovalAsync(DemoHubDriver orders, string approvalId)
	{
		using ApiResponse<WorkflowApprovalResponse> approval = await orders.Approvals
			.GetApprovalAsync(DemoHubs.ORDERS, approvalId, TestContext.Current.CancellationToken)
			.ConfigureAwait(false);
		return approval.Content!;
	}

	private static async Task<WorkflowApprovalResponse> DecidedAsync(DemoHubDriver orders, string approvalId)
	{
		Stopwatch waited = Stopwatch.StartNew();
		while (waited.Elapsed < TimeSpan.FromSeconds(60))
		{
			WorkflowApprovalResponse approval = await ApprovalAsync(orders, approvalId).ConfigureAwait(false);
			if (approval.Status != "Pending")
			{
				return approval;
			}

			await Task.Delay(100, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		throw new TimeoutException($"The approval {approvalId} was not decided.");
	}

	private static Dictionary<string, string?> Settings(string provider, string tenantKey, string destinationKey)
	{
		bool slack = provider == "Slack";
		return new Dictionary<string, string?>
		{
			[$"Demo:Chat:{provider}:{tenantKey}"] = slack ? TEAM : TENANT,
			[$"Demo:Chat:{provider}:{destinationKey}"] = slack ? CHANNEL : "19:approvals@thread.tacv2",
			[$"Demo:Chat:{provider}:Users:{(slack ? USER : TEAMS_USER)}"] = slack ? "sam" : "kim",
		};
	}

	/// <summary>The two connections, both pointed at the server that stands in for the services.</summary>
	private static Dictionary<string, string?> Connections(Uri services) => new()
	{
		["Connections:slack:Type"] = "slack",
		["Connections:slack:BaseAddress"] = new Uri(services, "api/").AbsoluteUri,
		["Connections:slack:Network:AllowLoopback"] = "true",
		["Connections:slack:Auth:Kind"] = "Bearer",
		["Connections:slack:Auth:Token"] = "demo-bot-token",
		["Connections:slack:SigningSecret"] = SIGNING_SECRET,
		["Connections:teamsbot:Type"] = "teamsbot",
		["Connections:teamsbot:BaseAddress"] = new Uri(services, "teams/").AbsoluteUri,
		["Connections:teamsbot:Network:AllowLoopback"] = "true",
		["Connections:teamsbot:Auth:Kind"] = "OAuth2",
		["Connections:teamsbot:Auth:TokenUrl"] = new Uri(services, "token").AbsoluteUri,
		["Connections:teamsbot:Auth:ClientId"] = "33333333-3333-3333-3333-333333333333",
		["Connections:teamsbot:Auth:ClientSecret"] = "demo-client-secret",
		["Connections:teamsbot:Auth:Scope"] = "https://api.botframework.com/.default",
	};

	private static IConfiguration Configuration(Dictionary<string, string?> settings)
		=> new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

	private static string[] Arguments(Dictionary<string, string?> settings)
		=> [.. settings.Select(static setting => $"--{setting.Key}={setting.Value}")];

	/// <summary>A server on this machine that answers what the gates ask of Slack and Teams, and keeps what they sent.</summary>
	private sealed class FakeChatServices : IAsyncDisposable
	{
		private readonly ConcurrentQueue<(string Path, string Body)> _received = new();

		private readonly WebApplication _app;

		private FakeChatServices(WebApplication app) => _app = app;

		public Uri Address => new(_app.Urls.First());

		public static async Task<FakeChatServices> StartAsync()
		{
			WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
			builder.WebHost.UseUrls("http://127.0.0.1:0");
			FakeChatServices services = new(builder.Build());
			services._app.Run(services.AnswerAsync);
			await services._app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			return services;
		}

		public async Task<string> ReceivedAsync(string path)
		{
			Stopwatch waited = Stopwatch.StartNew();
			while (waited.Elapsed < TimeSpan.FromSeconds(90))
			{
				foreach ((string Path, string Body) request in _received)
				{
					if (request.Path.StartsWith(path, StringComparison.Ordinal))
					{
						return request.Body;
					}
				}

				await Task.Delay(100, TestContext.Current.CancellationToken).ConfigureAwait(false);
			}

			throw new TimeoutException($"Nothing was sent to {path}; received: {string.Join(", ", _received.Select(static request => request.Path))}.");
		}

		public ValueTask DisposeAsync() => _app.DisposeAsync();

		private async Task AnswerAsync(HttpContext context)
		{
			using StreamReader reader = new(context.Request.Body, Encoding.UTF8);
			string body = await reader.ReadToEndAsync(context.RequestAborted).ConfigureAwait(false);
			string path = context.Request.Path.Value ?? string.Empty;
			_received.Enqueue((path, body));

			context.Response.ContentType = "application/json";
			await context.Response.WriteAsync(
				path switch
				{
					"/token" => """{"access_token":"demo-access-token","token_type":"Bearer","expires_in":3600}""",
					_ when path.StartsWith("/api/", StringComparison.Ordinal) => """{"ok":true,"channel":"C0123456789","ts":"1.000001"}""",
					_ => """{"id":"1"}""",
				},
				context.RequestAborted).ConfigureAwait(false);
		}
	}
}
