// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// What a verified activity does. The answer to a click has the shape of Microsoft's "Universal Action Model": the HTTP
/// status is <c>200</c> and the body holds <c>statusCode</c>, <c>type</c> and <c>value</c>, where a card replaces the one
/// that was clicked and a message leaves it as it is.
/// </summary>
public sealed partial class TeamsChatCallbackTests
{
	private const string CARD = "application/vnd.microsoft.card.adaptive";
	private const string MESSAGE = "application/vnd.microsoft.activity.message";
	private const string ERROR = "application/vnd.microsoft.error";

	[Fact]
	public async Task AnApprove_DecidesAsTheMappedUser_AndReturnsTheReplacedCard()
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		JsonNode answer = await AnswerAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		WorkflowApproval approval = await host.Store.ReadAsync(approvalId).ConfigureAwait(true);
		Assert.Equal(WorkflowApprovalStatus.Approved, approval.Status);
		Assert.Equal("alice", approval.DecidedBy);
		Assert.Null(Assert.Single(host.Store.Resolutions).Result.Reason);
		AssertReplaced(answer, "Approved from Teams");
		Assert.Equal([(new WorkflowChatIdentity(WorkflowChatProvider.Teams, ChatTestHost.TENANT, ChatTestHost.USER), ChatTestHost.HUB)], host.Mapper.Calls);
	}

	[Fact]
	public async Task ADeny_RecordsTheTypedReason()
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		JsonNode answer = await AnswerAsync(host, Invoke(approvalId, ApprovalDecision.Deny, "Not tonight")).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalStatus.Denied, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
		Assert.Equal("Not tonight", Assert.Single(host.Store.Resolutions).Result.Reason);
		AssertReplaced(answer, "Denied from Teams");
	}

	[Theory]
	[InlineData(null)]
	[InlineData("  ")]
	public async Task ADenyWithoutAReason_AsksForOne_AndKeepsTheCard(string? reason)
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		JsonNode answer = await AnswerAsync(host, Invoke(approvalId, ApprovalDecision.Deny, reason)).ConfigureAwait(true);

		AssertSaid(answer, "write a reason");
		await AssertPendingAsync(host, approvalId).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("no user", "not linked")]
	[InlineData("no user id", "not linked")]
	[InlineData("no right", "cannot decide")]
	[InlineData("no group", "cannot decide")]
	[InlineData("another hub", "cannot decide")]
	public async Task ARefusedDecision_SaysSo_AndKeepsTheCard(string what, string said)
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		JsonObject activity = Invoke(approvalId);
		switch (what)
		{
			case "no user":
				host.Mapper.Principal = static () => null;
				break;
			case "no user id":
				_ = activity["from"]!.AsObject().Remove("aadObjectId");
				break;
			case "no right":
				host.Mapper.Principal = static () => ChatTestHost.Person(scope: WorkflowApiPolicies.APPROVALS_READ);
				break;
			case "no group":
				host.Authorizer.Groups = [];
				break;
			default:
				host.Options.Teams!.AllowedTaskHubs.Clear();
				break;
		}

		JsonNode answer = await AnswerAsync(host, activity).ConfigureAwait(true);

		AssertSaid(answer, said);
		await AssertPendingAsync(host, approvalId).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(false, "already approved")]
	[InlineData(true, "has expired")]
	public async Task AnApprovalThatIsOver_SaysSo_AndTheCardLosesItsButtons(bool expired, string said)
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS, expiresIn: expired ? TimeSpan.FromMinutes(-1) : null);
		if (!expired)
		{
			_ = await AnswerAsync(host, Invoke(approvalId)).ConfigureAwait(true);
		}

		JsonNode answer = await AnswerAsync(host, Invoke(approvalId, ApprovalDecision.Deny, "Too late")).ConfigureAwait(true);

		AssertReplaced(answer, said);
		Assert.Equal(expired ? WorkflowApprovalStatus.Pending : WorkflowApprovalStatus.Approved, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Theory]
	[InlineData("another verb")]
	[InlineData("a verb that is not the decision")]
	[InlineData("another action type")]
	[InlineData("no data")]
	[InlineData("no card value")]
	[InlineData("a value of another form")]
	[InlineData("a reason that is no text")]
	[InlineData("an automatic refresh")]
	[InlineData("no value")]
	public async Task AnActionThatIsNotAButtonOfAnApprovalCard_DecidesNothing(string what)
	{
		using ChatTestHost host = TeamsHost();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		JsonObject activity = Invoke(approvalId);
		JsonObject action = activity["value"]!["action"]!.AsObject();
		switch (what)
		{
			case "another verb":
				action["verb"] = "refresh";
				break;
			case "a verb that is not the decision":
				action["verb"] = WorkflowTeamsCardIds.DENY_VERB;
				break;
			case "another action type":
				action["type"] = "Action.Submit";
				break;
			case "no data":
				_ = action.Remove("data");
				break;
			case "no card value":
				_ = action["data"]!.AsObject().Remove(WorkflowTeamsCardIds.VALUE_PROPERTY);
				break;
			case "a value of another form":
				action["data"]![WorkflowTeamsCardIds.VALUE_PROPERTY] = approvalId;
				break;
			case "a reason that is no text":
				action["data"]![WorkflowTeamsCardIds.REASON_INPUT] = 1;
				break;
			case "an automatic refresh":
				activity["value"]!["trigger"] = "automatic";
				break;
			default:
				_ = activity.Remove("value");
				break;
		}

		JsonNode answer = await AnswerAsync(host, activity).ConfigureAwait(true);

		Assert.Equal(400, (int)answer["statusCode"]!);
		Assert.Equal(ERROR, (string?)answer["type"]);
		Assert.Empty(host.Mapper.Calls);
		await AssertPendingAsync(host, approvalId).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("message", null, null)]
	[InlineData("invoke", "composeExtension/query", null)]
	[InlineData("conversationUpdate", null, null)]
	[InlineData("installationUpdate", null, "remove")]
	public async Task AnyOtherActivity_Is200_AndDoesNothing(string type, string? name, string? action)
	{
		using InformationLog log = new();
		using ChatTestHost host = TeamsHost(services: services => services.AddSingleton<ILoggerProvider>(log));
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Other(approvalId, type, name, action)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(host.Mapper.Calls);
		Assert.Empty(log.Lines);
		await AssertPendingAsync(host, approvalId).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("add")]
	[InlineData("add-upgrade")]
	public async Task AnInstall_IsLoggedWithItsConversationId_AndNoText(string action)
	{
		using InformationLog log = new();
		using ChatTestHost host = TeamsHost(services: services => services.AddSingleton<ILoggerProvider>(log));
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Other(approvalId, "installationUpdate", null, action)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		string line = Assert.Single(log.Lines);
		Assert.Contains("19:channel@thread.tacv2", line, StringComparison.Ordinal);
		Assert.DoesNotContain("A user", line, StringComparison.Ordinal);
		Assert.Empty(host.Mapper.Calls);
	}

	[Fact]
	public async Task AMapperThatFails_SaysThatSomethingWentWrong_AndKeepsTheCard()
	{
		using ChatTestHost host = TeamsHost();
		host.Mapper.Principal = static () => throw new InvalidOperationException("The directory is down.");
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		JsonNode answer = await AnswerAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		AssertSaid(answer, "Something went wrong");
		Assert.DoesNotContain("directory", answer.ToJsonString(), StringComparison.Ordinal);
		await AssertPendingAsync(host, approvalId).ConfigureAwait(true);
	}

	private static JsonObject Other(string approvalId, string type, string? name, string? action)
	{
		// The members of a click stay, so that only the kind of the activity tells the two apart.
		JsonObject activity = Invoke(approvalId);
		activity["type"] = type;
		if (name is null)
		{
			_ = activity.Remove("name");
		}
		else
		{
			activity["name"] = name;
		}

		if (action is not null)
		{
			activity["action"] = action;
		}

		return activity;
	}

	private static async Task<JsonNode> AnswerAsync(ChatTestHost host, JsonObject activity)
	{
		using HttpResponseMessage response = await SendAsync(host, activity).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
		return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
	}

	private static void AssertReplaced(JsonNode answer, string said)
	{
		Assert.Equal(200, (int)answer["statusCode"]!);
		Assert.Equal(CARD, (string?)answer["type"]);
		JsonNode card = answer["value"]!;
		Assert.Equal("AdaptiveCard", (string?)card["type"]);
		Assert.Null(card["actions"]);
		JsonNode block = Assert.Single(card["body"]!.AsArray())!;
		Assert.Equal("TextBlock", (string?)block["type"]);
		Assert.Contains(said, (string?)block["text"], StringComparison.Ordinal);
	}

	private static void AssertSaid(JsonNode answer, string said)
	{
		Assert.Equal(200, (int)answer["statusCode"]!);
		Assert.Equal(MESSAGE, (string?)answer["type"]);
		Assert.Contains(said, (string?)answer["value"], StringComparison.Ordinal);
	}

	private static async Task AssertPendingAsync(ChatTestHost host, string approvalId)
	{
		Assert.Empty(host.Store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await host.Store.ReadAsync(approvalId).ConfigureAwait(false)).Status);
	}

	/// <summary>Keeps what the Teams callback says at the level information.</summary>
	private sealed class InformationLog : ILoggerProvider, ILogger
	{
		public ConcurrentQueue<string> Lines { get; } = new();

		public ILogger CreateLogger(string categoryName)
			=> categoryName.EndsWith(".TeamsChatCallback", StringComparison.Ordinal) ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Information)
			{
				Lines.Enqueue(formatter(state, exception));
			}
		}

		public void Dispose()
		{
		}
	}
}
