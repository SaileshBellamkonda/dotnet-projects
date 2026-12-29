// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Api.Chat;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves who reaches the Teams callback route. A request is built as the Bot Connector builds one: an <c>invoke</c>
/// activity with a bearer token of the Connector. What a token and an activity have to hold is Microsoft's
/// "Authenticate requests with the Bot Connector API": issuer, audience, validity with five minutes of skew, signature,
/// the service address of the activity and the endorsement of its channel.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TeamsChatCallbackTests
{
	private const string ROUTE = "/v1/api/chat/teams";

	[Fact]
	public async Task ATokenOfTheConnectorForThisBot_ReachesTheRoute()
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("another issuer")]
	[InlineData("another bot")]
	[InlineData("another service address")]
	[InlineData("no service address")]
	[InlineData("expired")]
	[InlineData("not yet valid")]
	[InlineData("another key")]
	[InlineData("public key as secret")]
	[InlineData("unsigned")]
	[InlineData("a REST token")]
	[InlineData("not a token")]
	[InlineData("not a bearer token")]
	[InlineData("no token")]
	public async Task ATokenThatIsNotTheConnectorsForThisBot_Is401_AndNothingHappens(string what)
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		TeamsConnectorStandIn connector = host.Connector;
		string? token = what switch
		{
			"another issuer" => connector.Token(issuer: "https://sts.windows.net/d6d49420-f39b-4df7-a1dc-d59a935871db/"),
			"another bot" => connector.Token(audience: "11111111-2222-3333-4444-555555555555"),
			"another service address" => connector.Token(serviceUrl: "https://attacker.example/"),
			"no service address" => connector.Token(serviceUrl: null),
			"expired" => connector.Token(expiresIn: TimeSpan.FromMinutes(-6)),
			"not yet valid" => connector.Token(startsIn: TimeSpan.FromMinutes(6)),
			"another key" => TeamsConnectorStandIn.TokenOfAnotherKey(),
			"public key as secret" => connector.TokenSignedWithThePublicKey(),
			"unsigned" => TeamsConnectorStandIn.UnsignedToken(),
			"a REST token" => JwtTestTokenFactory.CreateToken(host.SigningKey, ChatTestHost.ISSUER, ChatTestHost.AUDIENCE, [WorkflowApiPolicies.APPROVALS_DECIDE]),
			"not a token" => "goldbull",
			"not a bearer token" => connector.Token(),
			_ => null,
		};

		using HttpResponseMessage response = await PostAsync(
			host,
			Invoke(approvalId).ToJsonString(),
			token,
			what == "not a bearer token" ? "Basic" : "Bearer").ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.Unauthorized).ConfigureAwait(true);
	}

	[Fact]
	public async Task ATokenThatEndedWithinTheSkew_StillPasses()
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await PostAsync(host, Invoke(approvalId).ToJsonString(), host.Connector.Token(expiresIn: TimeSpan.FromMinutes(-3))).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	/// <summary>A host may configure every JWT scheme at once, which must not widen what the scheme of the bot accepts.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[SuppressMessage("Security", "CA5404:Do not disable token validation checks", Justification = "The host settings this test proves to have no effect on the scheme of the bot.")]
	public async Task SettingsOfTheHostForEveryJwtScheme_DoNotWidenTheSchemeOfTheBot()
	{
		using ChatTestHost host = TeamsHost(services: static services => services.ConfigureAll<JwtBearerOptions>(static jwt =>
		{
			jwt.Events = new JwtBearerEvents();
			jwt.TokenValidationParameters.ValidateLifetime = false;
			jwt.TokenValidationParameters.ValidateAudience = false;
		}));
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage expired = await PostAsync(host, Invoke(approvalId).ToJsonString(), host.Connector.Token(expiresIn: TimeSpan.FromMinutes(-6))).ConfigureAwait(true);
		await AssertUntouchedAsync(host, approvalId, expired, HttpStatusCode.Unauthorized).ConfigureAwait(true);
		using HttpResponseMessage good = await SendAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, good.StatusCode);
	}

	/// <summary>The documentation asks for <c>403</c> when the signing key does not endorse the channel of the activity.</summary>
	/// <param name="endorsements">The channels of the key, comma separated, or <see langword="null"/> for none listed.</param>
	/// <returns>A task.</returns>
	[Theory]
	[InlineData("webchat,directline")]
	[InlineData("MSTEAMS")]
	[InlineData("")]
	[InlineData(null)]
	public async Task AKeyThatDoesNotEndorseTeams_Is403(string? endorsements)
	{
		using ChatTestHost host = TeamsHost();
		host.Connector.Endorsements = endorsements?.Split(',', StringSplitOptions.RemoveEmptyEntries);
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.Forbidden).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task WithoutTheAppIdOfTheBot_EveryRequestIs401(string? appId)
	{
		using ChatTestHost host = TeamsHost();
		host.Configuration["Connections:teams:Auth:ClientId"] = appId;
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.Unauthorized).ConfigureAwait(true);
	}

	/// <summary>
	/// Only Teams names its users itself: Web Chat and Direct Line let the client write the sender. The endorsement ties a
	/// key to a channel but does not choose the channel, so the route does.
	/// </summary>
	/// <param name="what">What is wrong with the activity.</param>
	/// <returns>A task.</returns>
	[Theory]
	[InlineData("webchat")]
	[InlineData("directline")]
	[InlineData("no channel")]
	[InlineData("foreign tenant")]
	[InlineData("no tenant")]
	[InlineData("tenant of the conversation differs")]
	[InlineData("tenant of the sender differs")]
	[InlineData("tenant is no text")]
	[InlineData("another service address")]
	[InlineData("no service address")]
	[InlineData("not an object")]
	[InlineData("not JSON")]
	[InlineData("a member twice")]
	public async Task AnActivityThatIsNotOfTeamsOrOfAnAllowedTenant_Is401(string what)
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		JsonObject activity = Invoke(approvalId);
		switch (what)
		{
			case "webchat" or "directline":
				activity["channelId"] = what;
				break;
			case "no channel":
				_ = activity.Remove("channelId");
				break;
			case "foreign tenant":
				activity["channelData"]!["tenant"]!["id"] = "T999";
				activity["conversation"]!["tenantId"] = "T999";
				break;
			case "no tenant":
				_ = activity.Remove("channelData");
				_ = activity["conversation"]!.AsObject().Remove("tenantId");
				break;
			case "tenant of the conversation differs":
				activity["conversation"]!["tenantId"] = "T999";
				break;
			case "tenant of the sender differs":
				activity["from"]!["tenantId"] = "T999";
				break;
			case "tenant is no text":
				activity["from"]!["tenantId"] = 100;
				break;
			case "another service address":
				activity["serviceUrl"] = "https://attacker.example/";
				break;
			case "no service address":
				_ = activity.Remove("serviceUrl");
				break;
		}

		string body = what switch
		{
			"not an object" => "[" + activity.ToJsonString() + "]",
			"not JSON" => "goldbull",
			"a member twice" => "{\"channelId\":\"msteams\"," + activity.ToJsonString()[1..],
			_ => activity.ToJsonString(),
		};

		using HttpResponseMessage response = await PostAsync(host, body, host.Connector.Token()).ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.Unauthorized).ConfigureAwait(true);
	}

	[Fact]
	public async Task ABodyOverTheLimit_Is413()
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		JsonObject activity = Invoke(approvalId);
		activity["padding"] = new string('a', 1024 * 1024);

		using HttpResponseMessage response = await SendAsync(host, activity).ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.RequestEntityTooLarge).ConfigureAwait(true);
	}

	[Fact]
	public async Task RepeatedRefusals_AreThrottled_AndAGoodRequestIsStillServed()
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		HttpStatusCode status = HttpStatusCode.Unauthorized;
		for (int attempt = 0; attempt < 500 && status == HttpStatusCode.Unauthorized; attempt++)
		{
			using HttpResponseMessage refused = await PostAsync(host, Invoke(approvalId).ToJsonString(), "goldbull").ConfigureAwait(true);
			status = refused.StatusCode;
		}

		using HttpResponseMessage right = await SendAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.TooManyRequests, status);
		Assert.Equal(HttpStatusCode.OK, right.StatusCode);
	}

	[Fact]
	public async Task WithAuthorizationDisabled_ABadToken_IsStill401()
	{
		using ChatTestHost host = TeamsHost(secured: false);
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage bad = await PostAsync(host, Invoke(approvalId).ToJsonString(), host.Connector.Token(audience: "another-bot")).ConfigureAwait(true);
		using HttpResponseMessage none = await PostAsync(host, Invoke(approvalId).ToJsonString(), token: null).ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, bad, HttpStatusCode.Unauthorized).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
	}

	// The scheme of the bot is then the default of the host, so ASP.NET Core has authenticated with it before the handler does.
	[Fact]
	public async Task WithAuthorizationDisabled_AGoodTokenStillDecides()
	{
		using ChatTestHost host = TeamsHost(secured: false);
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		_ = await AnswerAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalStatus.Approved, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	/// <summary>
	/// The scheme of the bot is the only one of this host, which would make ASP.NET Core run it for every request. It
	/// answers on its own route only, so no other request is judged by it or makes it fetch the keys of the Connector.
	/// </summary>
	/// <returns>A task.</returns>
	[Fact]
	public async Task TheSchemeOfTheBot_JudgesNoOtherRoute()
	{
		using ChatTestHost host = TeamsHost(secured: false);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Connector.Token());

		using HttpResponseMessage response = await http.GetAsync(
			new Uri($"/v1/api/{ChatTestHost.HUB}/approvals", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(0, host.Connector.Requests);
	}

	[Fact]
	public async Task BesideTheSchemesOfTheApi_TheDefaultStaysAndARestCallerIsJudgedAsBefore()
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		IAuthenticationSchemeProvider schemes = host.Services.GetRequiredService<IAuthenticationSchemeProvider>();

		AuthenticationScheme? defaultScheme = await schemes.GetDefaultAuthenticateSchemeAsync().ConfigureAwait(true);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Connector.Token());
		using HttpResponseMessage asBot = await http.GetAsync(
			new Uri($"/v1/api/{ChatTestHost.HUB}/approvals", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage asPerson = await host.ApproveOverRestAsync(approvalId, "alice").ConfigureAwait(true);

		Assert.Equal("Selector", defaultScheme?.Name);
		Assert.Equal(HttpStatusCode.Unauthorized, asBot.StatusCode);
		Assert.True(asPerson.IsSuccessStatusCode, asPerson.StatusCode.ToString());
	}

	[Fact]
	public async Task WithoutTeams_ThereIsNoRoute()
	{
		using ChatTestHost host = new();

		using HttpResponseMessage response = await SendAsync(host, Invoke("any")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	private static ChatTestHost TeamsHost(bool secured = true, Action<IServiceCollection>? services = null)
	{
		ChatTestHost host = new(secured, services);
		host.Options.Teams = new WorkflowChatProviderOptions { Connection = "teams" };
		host.Options.Teams.AllowedTenants.Add(ChatTestHost.TENANT);
		host.Options.Teams.AllowedTaskHubs.Add(ChatTestHost.HUB);
		return host;
	}

	/// <summary>
	/// The activity of a click on an <c>Action.Execute</c> button, with the members Microsoft documents for the invoke
	/// <c>adaptiveCard/action</c>: the action with its verb and its data, into which the card inputs are merged.
	/// </summary>
	private static JsonObject Invoke(string approvalId, ApprovalDecision decision = ApprovalDecision.Approve, string? reason = null)
	{
		JsonObject data = new()
		{
			[WorkflowTeamsCardIds.VALUE_PROPERTY] = new WorkflowChatCardValue(1, ChatTestHost.HUB, approvalId, decision).Serialize(),
		};
		if (reason is not null)
		{
			data[WorkflowTeamsCardIds.REASON_INPUT] = reason;
		}

		return new JsonObject
		{
			["type"] = "invoke",
			["name"] = "adaptiveCard/action",
			["id"] = "f:1",
			["channelId"] = "msteams",
			["serviceUrl"] = TeamsConnectorStandIn.SERVICE_URL,
			["from"] = new JsonObject { ["id"] = "29:user", ["name"] = "A user", ["aadObjectId"] = ChatTestHost.USER },
			["conversation"] = new JsonObject { ["id"] = "19:channel@thread.tacv2", ["tenantId"] = ChatTestHost.TENANT },
			["recipient"] = new JsonObject { ["id"] = "28:" + TeamsConnectorStandIn.APP_ID },
			["channelData"] = new JsonObject { ["tenant"] = new JsonObject { ["id"] = ChatTestHost.TENANT } },
			["value"] = new JsonObject
			{
				["action"] = new JsonObject
				{
					["type"] = "Action.Execute",
					["verb"] = decision == ApprovalDecision.Approve ? WorkflowTeamsCardIds.APPROVE_VERB : WorkflowTeamsCardIds.DENY_VERB,
					["data"] = data,
				},
				["trigger"] = "manual",
			},
		};
	}

	private static Task<HttpResponseMessage> SendAsync(ChatTestHost host, JsonObject activity)
		=> PostAsync(host, activity.ToJsonString(), host.Connector.Token());

	private static async Task<HttpResponseMessage> PostAsync(ChatTestHost host, string body, string? token, string scheme = "Bearer")
	{
		using HttpClient http = host.CreateClient();
		if (token is not null)
		{
			http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(scheme, token);
		}

		using StringContent content = new(body, Encoding.UTF8, "application/json");
		return await http.PostAsync(new Uri(ROUTE, UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static async Task AssertUntouchedAsync(ChatTestHost host, string approvalId, HttpResponseMessage response, HttpStatusCode status)
	{
		Assert.Equal(status, response.StatusCode);
		Assert.Empty(host.Mapper.Calls);
		Assert.Empty(host.Store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await host.Store.ReadAsync(approvalId).ConfigureAwait(false)).Status);
	}
}
