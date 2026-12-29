// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Authentication;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the Slack callback route. A request is built as Slack builds an interaction: a form field <c>payload</c> with
/// the <c>block_actions</c> JSON, signed with <c>v0</c> over the timestamp and the raw body. The signature and the payload
/// members are those of Slack's documentation of request verification and of interaction payloads.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackChatCallbackTests
{
	private const string ROUTE = "/v1/api/chat/slack";
	private const string RESPONSE_URL = "https://hooks.slack.com/actions/T100/1/answer-token";

	[Fact]
	public async Task ASignedApprove_DecidesAsTheMappedUser_AndReplacesTheCard()
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId)).ConfigureAwait(true);
		(Uri address, JsonNode answer) = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		WorkflowApproval approval = await host.Store.ReadAsync(approvalId).ConfigureAwait(true);
		Assert.Equal(WorkflowApprovalStatus.Approved, approval.Status);
		Assert.Equal("alice", approval.DecidedBy);
		Assert.Equal(new Uri(RESPONSE_URL), address);
		Assert.True((bool)answer["replace_original"]!);
		Assert.Equal(["header", "section", "section"], BlockTypes(answer));
		Assert.Contains("Restart the core router", answer["blocks"]!.ToJsonString(), StringComparison.Ordinal);
		Assert.Contains("Approved", (string)answer["blocks"]![2]!["text"]!["text"]!, StringComparison.Ordinal);
		Assert.Equal([(new WorkflowChatIdentity(WorkflowChatProvider.Slack, ChatTestHost.TENANT, ChatTestHost.USER), ChatTestHost.HUB)], host.Mapper.Calls);
	}

	[Fact]
	public async Task ASignedDeny_RecordsTheTypedReason()
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId, ApprovalDecision.Deny, reason: "Not tonight + not tomorrow")).ConfigureAwait(true);
		(_, JsonNode answer) = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(WorkflowApprovalStatus.Denied, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
		Assert.Equal("Not tonight + not tomorrow", Assert.Single(host.Store.Resolutions).Result.Reason);
		Assert.True((bool)answer["replace_original"]!);
	}

	[Fact]
	public async Task TheRequestIsAnswered_BeforeTheDecisionIsTaken()
	{
		// Slack waits three seconds. The mapper here does not answer until the response is in, over a real server.
		using ChatTestHost host = new() { UseKestrel = true };
		TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Mapper.Ready = ready.Task;
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Empty(host.Store.Resolutions);
		ready.SetResult();
		_ = await AnswerAsync(host).ConfigureAwait(true);
		Assert.Single(host.Store.Resolutions);
	}

	[Theory]
	[InlineData("another secret")]
	[InlineData("another body")]
	[InlineData("stale")]
	[InlineData("from the future")]
	[InlineData("no signature")]
	[InlineData("no timestamp")]
	[InlineData("unsigned")]
	public async Task ARequestThatDoesNotVerify_Is401_AndNothingHappens(string what)
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		string body = Form(Click(approvalId));
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		long timestamp = what switch { "stale" => now - 400, "from the future" => now + 400, _ => now };
		string signature = Sign(what == "another secret" ? "another-secret-of-enough-length" : ChatTestHost.SIGNING_SECRET, timestamp, what == "another body" ? Form(Click("another")) : body);

		using HttpResponseMessage response = await PostAsync(
			host,
			body,
			what is "no timestamp" or "unsigned" ? null : timestamp,
			what is "no signature" or "unsigned" ? null : signature).ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.Unauthorized).ConfigureAwait(true);
	}

	[Fact]
	public async Task WithAuthorizationDisabled_ABadSignature_IsStill401()
	{
		using ChatTestHost host = new(secured: false);
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId), secret: "another-secret-of-enough-length").ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.Unauthorized).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("secret:config:Test:Short")]
	public async Task WithoutAUsableSigningSecret_EveryRequestIs401(string? reference)
	{
		using CapturedLog log = new();
		using ChatTestHost host = new(services: services => services.AddSingleton<ILoggerProvider>(log));
		host.Configuration["Connections:slack:SigningSecret"] = reference;
		host.Configuration["Test:Short"] = "short";
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId), secret: "short").ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.Unauthorized).ConfigureAwait(true);
	}

	[Fact]
	public async Task TheSecretThatIsBeingRotatedOut_StillVerifies()
	{
		using ChatTestHost host = new();
		host.Configuration["Connections:slack:PreviousSigningSecret"] = "secret:config:Test:Previous";
		host.Configuration["Test:Previous"] = "the-previous-signing-secret-32-chars";
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId), secret: "the-previous-signing-secret-32-chars").ConfigureAwait(true);
		_ = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Single(host.Store.Resolutions);
	}

	[Fact]
	public async Task RepeatedRefusals_AreThrottled_AndASignedRequestIsStillServed()
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		HttpStatusCode status = HttpStatusCode.Unauthorized;
		for (int attempt = 0; attempt < 500 && status == HttpStatusCode.Unauthorized; attempt++)
		{
			using HttpResponseMessage refused = await SendAsync(host, Click(approvalId), secret: "another-secret-of-enough-length").ConfigureAwait(true);
			status = refused.StatusCode;
		}

		Assert.Equal(HttpStatusCode.TooManyRequests, status);
		Assert.Empty(host.Store.Resolutions);

		using HttpResponseMessage right = await SendAsync(host, Click(approvalId)).ConfigureAwait(true);
		_ = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, right.StatusCode);
		Assert.Single(host.Store.Resolutions);
	}

	[Fact]
	public async Task ABodyOverTheLimit_Is413()
	{
		using ChatTestHost host = new();
		string body = Form(Click("any")) + "&padding=" + new string('a', 1024 * 1024);
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

		using HttpResponseMessage response = await PostAsync(host, body, now, Sign(ChatTestHost.SIGNING_SECRET, now, body)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
		Assert.Empty(host.Mapper.Calls);
	}

	[Theory]
	[InlineData("another group", "You cannot decide this approval")]
	[InlineData("hidden name", "You cannot decide this approval")]
	[InlineData("unknown approval", "You cannot decide this approval")]
	[InlineData("hub not allowed", "You cannot decide this approval")]
	[InlineData("foreign user", "You cannot decide this approval")]
	[InlineData("foreign installation", "You cannot decide this approval")]
	[InlineData("no installation", "You cannot decide this approval")]
	[InlineData("not linked", "not linked")]
	[InlineData("deny without reason", "write a reason")]
	public async Task ARefusedClick_IsAnsweredPrivately_AndKeepsTheCard(string why, string said)
	{
		using ChatTestHost host = new(services: services =>
		{
			if (why == "hidden name")
			{
				services.AddSingleton<IWorkflowNameAuthorizer>(new FakeWorkflowNameAuthorizer("Orders*"));
			}
		})
		{
			Store = new FakeApprovalWorkflowStore { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, "inst-1", "exec-1") with { Name = "Payroll" } },
		};
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		if (why == "another group")
		{
			host.Authorizer.Groups = ["finance"];
		}

		if (why == "not linked")
		{
			host.Mapper.Principal = static () => null;
		}

		// In a channel shared with another workspace the user and the installation name different teams, so both are asked.
		string click = why switch
		{
			"unknown approval" => Click("no-such-approval"),
			"hub not allowed" => Click(approvalId, hub: "finance"),
			"foreign user" => Click(approvalId, userTeam: "T999"),
			"foreign installation" => Click(approvalId, installedTeam: "T999"),
			"no installation" => Click(approvalId, installedTeam: null),
			"deny without reason" => Click(approvalId, ApprovalDecision.Deny),
			_ => Click(approvalId),
		};

		using HttpResponseMessage response = await SendAsync(host, click).ConfigureAwait(true);
		(_, JsonNode answer) = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal("ephemeral", (string)answer["response_type"]!);
		Assert.False((bool)answer["replace_original"]!);
		Assert.Contains(said, (string)answer["text"]!, StringComparison.Ordinal);
		Assert.Null(answer["blocks"]);
		await AssertPendingAsync(host, approvalId, response).ConfigureAwait(true);
		if (why is "hub not allowed" or "foreign user" or "foreign installation" or "no installation")
		{
			Assert.Empty(host.Mapper.Calls);
		}
	}

	[Theory]
	[InlineData(false, "already approved")]
	[InlineData(true, "has expired")]
	public async Task AnApprovalThatIsOver_SaysSo_AndTheCardLosesItsButtons(bool expired, string said)
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS, expiresIn: expired ? TimeSpan.FromMinutes(-1) : null);
		if (!expired)
		{
			_ = await host.DecideAsync(approvalId).ConfigureAwait(true);
		}

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId, ApprovalDecision.Deny, reason: "Too late")).ConfigureAwait(true);
		(_, JsonNode answer) = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True((bool)answer["replace_original"]!);
		Assert.Equal(["header", "section", "section"], BlockTypes(answer));
		Assert.Contains(said, (string)answer["blocks"]![2]!["text"]!["text"]!, StringComparison.Ordinal);
		Assert.Equal(expired ? WorkflowApprovalStatus.Pending : WorkflowApprovalStatus.Approved, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Theory]
	[InlineData("another type")]
	[InlineData("another action")]
	[InlineData("no card value")]
	[InlineData("another decision than the button")]
	[InlineData("two actions")]
	[InlineData("not JSON")]
	[InlineData("no payload")]
	public async Task AnythingButAClickOfACardButton_IsAcknowledged_AndIgnored(string what)
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		string body = what switch
		{
			"another type" => Form(Click(approvalId, type: "view_submission")),
			"another action" => Form(Click(approvalId, actionId: "open_link")),
			"no card value" => Form(Click(approvalId, value: "approve")),
			"another decision than the button" => Form(Click(approvalId, ApprovalDecision.Deny, actionId: WorkflowSlackCardIds.APPROVE_ACTION)),
			"two actions" => Form(Click(approvalId, actions: 2)),
			"not JSON" => Form("{"),
			_ => "ssl_check=1",
		};
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

		using HttpResponseMessage response = await PostAsync(host, body, now, Sign(ChatTestHost.SIGNING_SECRET, now, body)).ConfigureAwait(true);

		await AssertUntouchedAsync(host, approvalId, response, HttpStatusCode.OK).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("http://hooks.slack.com/actions/x")]
	[InlineData("https://hooks.slack.com.example.com/actions/x")]
	[InlineData("https://example.com/https://hooks.slack.com")]
	[InlineData("https://hooks.slack.com:8443/actions/x")]
	[InlineData("https://user@hooks.slack.com/actions/x")]
	[InlineData("/actions/x")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The text as a payload carries it, also where it is no address.")]
	public async Task AnAnswerIsSentToSlackOnly(string responseUrl)
	{
		using CapturedLog log = new();
		using ChatTestHost host = new(services: services => services.AddSingleton<ILoggerProvider>(log));
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId, responseUrl: responseUrl)).ConfigureAwait(true);
		string warning = await log.NextAsync().ConfigureAwait(true);

		// The click is signed by Slack, so it decides; only the answer has nowhere to go.
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains(approvalId, warning, StringComparison.Ordinal);
		Assert.DoesNotContain(responseUrl, warning, StringComparison.Ordinal);
		Assert.Equal(0, host.Slack.Waiting);
		Assert.Single(host.Store.Resolutions);
	}

	[Fact]
	public async Task AFailureWhileDeciding_IsAnswered_AndLogged()
	{
		using CapturedLog log = new();
		using ChatTestHost host = new(services: services => services.AddSingleton<ILoggerProvider>(log));
		host.Mapper.Principal = static () => throw new InvalidOperationException("The directory is down.");
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId)).ConfigureAwait(true);
		(_, JsonNode answer) = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal("ephemeral", (string)answer["response_type"]!);
		Assert.DoesNotContain("directory", answer.ToJsonString(), StringComparison.Ordinal);
		Assert.Contains("The directory is down.", Assert.Single(log.Warnings), StringComparison.Ordinal);
		await AssertPendingAsync(host, approvalId, response).ConfigureAwait(true);
	}

	[Fact]
	public async Task WithoutSlackSettings_ThereIsNoRoute()
	{
		using ChatTestHost host = new(services: static services => services.AddAuthentication()
			.AddScheme<AuthenticationSchemeOptions, ChatApprovalRegistrationTests.StandInHandler>(Chat.WorkflowChatSchemes.TEAMS, static _ => { }));
		host.Options.Slack = null;
		host.Options.Teams = new WorkflowChatProviderOptions { Connection = "teams" };

		using HttpResponseMessage response = await SendAsync(host, Click("any")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	/// <summary>The interaction payload of a click on the card the Slack gate posts.</summary>
	private static string Click(
		string approvalId,
		ApprovalDecision decision = ApprovalDecision.Approve,
		string? reason = null,
		string hub = ChatTestHost.HUB,
		string userTeam = ChatTestHost.TENANT,
		string? installedTeam = ChatTestHost.TENANT,
		string? actionId = null,
		string? value = null,
		string type = "block_actions",
		string responseUrl = RESPONSE_URL,
		int actions = 1)
	{
		JsonArray clicked = [];
		for (int index = 0; index < actions; index++)
		{
			clicked.Add((JsonNode)new JsonObject
			{
				["type"] = "button",
				["block_id"] = WorkflowSlackCardIds.DECISION_BLOCK,
				["action_id"] = actionId ?? (decision == ApprovalDecision.Approve ? WorkflowSlackCardIds.APPROVE_ACTION : WorkflowSlackCardIds.DENY_ACTION),
				["value"] = value ?? new WorkflowChatCardValue(WorkflowChatCardValue.CURRENT_VERSION, hub, approvalId, decision).Serialize(),
			});
		}

		return new JsonObject
		{
			["type"] = type,
			["user"] = new JsonObject { ["id"] = ChatTestHost.USER, ["team_id"] = userTeam, ["name"] = "alice" },
			["team"] = installedTeam is null ? null : new JsonObject { ["id"] = installedTeam },
			["response_url"] = responseUrl,
			["actions"] = clicked,
			["state"] = new JsonObject
			{
				["values"] = new JsonObject
				{
					[WorkflowSlackCardIds.REASON_BLOCK] = new JsonObject
					{
						[WorkflowSlackCardIds.REASON_ACTION] = new JsonObject { ["type"] = "plain_text_input", ["value"] = reason },
					},
				},
			},
			["message"] = new JsonObject
			{
				["blocks"] = new JsonArray(
					new JsonObject { ["type"] = "header", ["text"] = new JsonObject { ["type"] = "plain_text", ["text"] = "Approval requested" } },
					new JsonObject { ["type"] = "section", ["text"] = new JsonObject { ["type"] = "plain_text", ["text"] = "Restart the core router" } },
					new JsonObject { ["type"] = "input", ["block_id"] = WorkflowSlackCardIds.REASON_BLOCK },
					new JsonObject { ["type"] = "actions", ["block_id"] = WorkflowSlackCardIds.DECISION_BLOCK }),
			},
		}.ToJsonString();
	}

	private static string Form(string payload) => "payload=" + WebUtility.UrlEncode(payload);

	private static string Sign(string secret, long timestamp, string body)
		=> "v0=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"v0:{timestamp}:{body}")));

	private static Task<HttpResponseMessage> SendAsync(ChatTestHost host, string payload, string secret = ChatTestHost.SIGNING_SECRET)
	{
		string body = Form(payload);
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		return PostAsync(host, body, now, Sign(secret, now, body));
	}

	private static async Task<HttpResponseMessage> PostAsync(ChatTestHost host, string body, long? timestamp, string? signature)
	{
		using HttpClient http = host.CreateClient();
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri(ROUTE, UriKind.Relative))
		{
			Content = new StringContent(body, MediaTypeHeaderValue.Parse("application/x-www-form-urlencoded")),
		};
		if (timestamp is not null)
		{
			request.Headers.Add("X-Slack-Request-Timestamp", timestamp.Value.ToString(CultureInfo.InvariantCulture));
		}

		if (signature is not null)
		{
			request.Headers.Add("X-Slack-Signature", signature);
		}

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));
		return await http.SendAsync(request, limit.Token).ConfigureAwait(false);
	}

	private static async Task<(Uri Address, JsonNode Answer)> AnswerAsync(ChatTestHost host)
	{
		(Uri address, string body) = await host.Slack.NextAsync().ConfigureAwait(false);
		return (address, JsonNode.Parse(body)!);
	}

	private static string[] BlockTypes(JsonNode answer)
		=> [.. answer["blocks"]!.AsArray().Select(static block => (string)block!["type"]!)];

	private static async Task AssertPendingAsync(ChatTestHost host, string approvalId, HttpResponseMessage response)
	{
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Empty(host.Store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await host.Store.ReadAsync(approvalId).ConfigureAwait(false)).Status);
	}

	private static async Task AssertUntouchedAsync(ChatTestHost host, string approvalId, HttpResponseMessage response, HttpStatusCode expected)
	{
		Assert.Equal(expected, response.StatusCode);
		Assert.Empty(host.Mapper.Calls);
		Assert.Empty(host.Store.Resolutions);
		Assert.Equal(0, host.Slack.Waiting);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await host.Store.ReadAsync(approvalId).ConfigureAwait(false)).Status);
	}
}
