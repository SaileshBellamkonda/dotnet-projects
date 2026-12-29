// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Security.Claims;

using GoldBull.Workflow.Api.Chat;
using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves that a chat decision is judged as a REST decision of the mapped principal is, records the same decider, and that
/// every refusal leaves the approval pending with nothing offered to the store.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChatApprovalDecisionTests
{
	[Fact]
	public async Task AMappedUser_IsRecordedAsTheSameDeciderAsOverRest()
	{
		using ChatTestHost host = new();
		string overRest = host.Store.Open(ChatTestHost.OPERATIONS);
		string overChat = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await host.ApproveOverRestAsync(overRest, "alice").ConfigureAwait(true);
		WorkflowChatDecision decision = await host.DecideAsync(overChat).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal(WorkflowChatDecisionOutcome.Accepted, decision.Outcome);
		Assert.Equal(overChat, decision.Approval?.Request.ApprovalId);
		WorkflowApproval rest = await host.Store.ReadAsync(overRest).ConfigureAwait(true);
		WorkflowApproval chat = await host.Store.ReadAsync(overChat).ConfigureAwait(true);
		Assert.Equal("alice", chat.DecidedBy);
		Assert.Equal(rest.DecidedBy, chat.DecidedBy);
		Assert.Equal(WorkflowApprovalStatus.Approved, chat.Status);
		Assert.Equal([(new WorkflowChatIdentity(WorkflowChatProvider.Slack, ChatTestHost.TENANT, ChatTestHost.USER), ChatTestHost.HUB)], host.Mapper.Calls);
	}

	[Fact]
	public async Task ADenyWithAReason_IsRecorded()
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(approvalId, ApprovalDecision.Deny, "Not tonight").ConfigureAwait(true);

		Assert.Equal(WorkflowChatDecisionOutcome.Accepted, decision.Outcome);
		Assert.Equal(WorkflowApprovalStatus.Denied, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
		Assert.Equal("Not tonight", Assert.Single(host.Store.Resolutions).Result.Reason);
	}

	[Fact]
	public async Task AHubClaimThatNamesTheHub_IsAccepted()
	{
		// With the refusal below this proves that the policy sees the hub of the card as the hub of the request.
		using ChatTestHost host = new();
		host.Mapper.Principal = static () => ChatTestHost.Person(claims: new Claim("workflow_hub", ChatTestHost.HUB));
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(approvalId).ConfigureAwait(true);

		Assert.Equal(WorkflowChatDecisionOutcome.Accepted, decision.Outcome);
	}

	[Theory]
	[InlineData("no mapper")]
	[InlineData("no principal")]
	[InlineData("unauthenticated")]
	[InlineData("no subject")]
	[InlineData("application token")]
	[InlineData("api key")]
	public async Task AUserWhoIsNoSignedInPerson_IsNotLinked(string who)
	{
		using ChatTestHost host = new();
		host.RegisterMapper = who != "no mapper";
		host.Mapper.Principal = who switch
		{
			"unauthenticated" => static () => new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "alice"), new Claim("scope", WorkflowApiPolicies.APPROVALS_DECIDE)])),
			"no subject" => static () => ChatTestHost.Person(subject: null),
			"application token" => static () => ChatTestHost.Person(claims: new Claim("idtyp", "app")),
			"api key" => static () => new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "alice"), new Claim("scope", WorkflowApiPolicies.APPROVALS_DECIDE)], "ApiKey")),
			_ => static () => null,
		};

		await AssertRefusedAsync(host, WorkflowChatDecisionOutcome.NotLinked).ConfigureAwait(true);
	}

	[Fact]
	public async Task WithAuthorizationDisabled_AUserWithoutAnId_IsStillNotLinked()
	{
		// REST would accept this decision with no decider; chat never records an anonymous one.
		using ChatTestHost host = new(secured: false);
		host.Mapper.Principal = static () => ChatTestHost.Person(subject: null);

		await AssertRefusedAsync(host, WorkflowChatDecisionOutcome.NotLinked).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("missing scope")]
	[InlineData("another hub claim")]
	[InlineData("another group")]
	[InlineData("no authorizer group")]
	[InlineData("tenant not allowed")]
	[InlineData("no allowed tenant")]
	[InlineData("hub not allowed")]
	[InlineData("no allowed hub")]
	public async Task AUserWithoutTheRight_IsRefused(string why)
	{
		using ChatTestHost host = new();
		switch (why)
		{
			case "missing scope":
				host.Mapper.Principal = static () => ChatTestHost.Person(scope: WorkflowApiPolicies.APPROVALS_READ);
				break;
			case "another hub claim":
				host.Mapper.Principal = static () => ChatTestHost.Person(claims: new Claim("workflow_hub", "finance"));
				break;
			case "another group":
				host.Authorizer.Groups = ["finance"];
				break;
			case "no authorizer group":
				host.Authorizer.Groups = [];
				break;
			case "tenant not allowed":
				host.Options.Slack!.AllowedTenants[0] = "T999";
				break;
			case "no allowed tenant":
				host.Options.Slack!.AllowedTenants.Clear();
				break;
			case "hub not allowed":
				host.Options.Slack!.AllowedTaskHubs[0] = "finance";
				break;
			default:
				host.Options.Slack!.AllowedTaskHubs.Clear();
				break;
		}

		await AssertRefusedAsync(host, WorkflowChatDecisionOutcome.Refused).ConfigureAwait(true);
	}

	[Fact]
	public async Task AChatServiceThatIsNotSet_DecidesNothing()
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(
			new WorkflowChatIdentity(WorkflowChatProvider.Teams, ChatTestHost.TENANT, ChatTestHost.USER),
			new WorkflowChatCardValue(1, ChatTestHost.HUB, approvalId, ApprovalDecision.Approve)).ConfigureAwait(true);

		Assert.Equal(new WorkflowChatDecision(WorkflowChatDecisionOutcome.Refused), decision);
		Assert.Empty(host.Store.Resolutions);
		Assert.Empty(host.Mapper.Calls);
	}

	[Fact]
	public async Task ATenantThatIsNotAllowed_NeverReachesTheMapper()
	{
		using ChatTestHost host = new();
		host.Options.Slack!.AllowedTenants[0] = "T999";

		await AssertRefusedAsync(host, WorkflowChatDecisionOutcome.Refused).ConfigureAwait(true);

		Assert.Empty(host.Mapper.Calls);
	}

	[Fact]
	public async Task AnAllowedHubThatIsNotServed_IsRefused()
	{
		using ChatTestHost host = new();
		host.Options.Slack!.AllowedTaskHubs.Add("unknown-hub");
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(
			new WorkflowChatIdentity(WorkflowChatProvider.Slack, ChatTestHost.TENANT, ChatTestHost.USER),
			new WorkflowChatCardValue(1, "unknown-hub", approvalId, ApprovalDecision.Approve)).ConfigureAwait(true);

		Assert.Equal(WorkflowChatDecisionOutcome.Refused, decision.Outcome);
		Assert.Empty(host.Store.Resolutions);
	}

	[Theory]
	[InlineData("Orders", WorkflowChatDecisionOutcome.Accepted)]
	[InlineData("Payroll", WorkflowChatDecisionOutcome.Refused)]
	public async Task TheWorkflowNamesOfTheUser_Apply(string requester, object expected)
	{
		using ChatTestHost host = new(services: services => services.AddSingleton<IWorkflowNameAuthorizer>(new FakeWorkflowNameAuthorizer("Orders*")))
		{
			Store = new FakeApprovalWorkflowStore { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, "inst-1", "exec-1") with { Name = requester } },
		};
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(approvalId).ConfigureAwait(true);

		Assert.Equal((WorkflowChatDecisionOutcome)expected, decision.Outcome);
		Assert.Equal(requester == "Orders" ? 1 : 0, host.Store.Resolutions.Count);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("  ")]
	public async Task ADenyWithoutAReason_AsksForOne(string? reason)
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(approvalId, ApprovalDecision.Deny, reason).ConfigureAwait(true);

		Assert.Equal(WorkflowChatDecisionOutcome.ReasonRequired, decision.Outcome);
		Assert.Empty(host.Store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Fact]
	public async Task ADenyWithoutAReason_ByAUserWithoutTheRight_IsRefused()
	{
		using ChatTestHost host = new();
		host.Authorizer.Groups = ["finance"];
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(approvalId, ApprovalDecision.Deny).ConfigureAwait(true);

		Assert.Equal(new WorkflowChatDecision(WorkflowChatDecisionOutcome.Refused), decision);
	}

	[Fact]
	public async Task ADecidedApproval_SaysSo_AlsoForADenyWithoutAReason()
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);
		_ = await host.DecideAsync(approvalId).ConfigureAwait(true);

		WorkflowChatDecision again = await host.DecideAsync(approvalId, ApprovalDecision.Deny, "Too late").ConfigureAwait(true);
		WorkflowChatDecision withoutReason = await host.DecideAsync(approvalId, ApprovalDecision.Deny).ConfigureAwait(true);

		Assert.Equal(WorkflowChatDecisionOutcome.AlreadyDecided, again.Outcome);
		Assert.Equal(WorkflowChatDecisionOutcome.AlreadyDecided, withoutReason.Outcome);
		Assert.Equal(approvalId, again.Approval?.Request.ApprovalId);
		Assert.Equal(WorkflowApprovalStatus.Approved, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnExpiredApproval_SaysSo(bool timedOut)
	{
		using ChatTestHost host = new();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS, expiresIn: TimeSpan.FromMinutes(-1));
		if (timedOut)
		{
			host.Store.RecordDueTimeouts();
		}

		WorkflowChatDecision approve = await host.DecideAsync(approvalId).ConfigureAwait(true);

		Assert.Equal(WorkflowChatDecisionOutcome.Expired, approve.Outcome);
		if (timedOut)
		{
			Assert.Equal(WorkflowChatDecisionOutcome.Expired, (await host.DecideAsync(approvalId, ApprovalDecision.Deny).ConfigureAwait(true)).Outcome);
		}
	}

	[Fact]
	public async Task ARefusal_LogsIdsOnly_AndIsCounted()
	{
		using CapturedLog log = new();
		using ChatTestHost host = new(services: services => services.AddSingleton<ILoggerProvider>(log));
		host.Mapper.Principal = static () => ChatTestHost.Person(subject: null, claims: new Claim("name", "Alice Example"));
		IMeterFactory meters = host.Services.GetRequiredService<IMeterFactory>();
		ConcurrentQueue<(long Value, string Tags)> measured = new();
		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, subscriber) =>
		{
			if (instrument.Meter.Name == "GoldBull.Workflow.Api" && ReferenceEquals(instrument.Meter.Scope, meters))
			{
				subscriber.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
			measured.Enqueue((value, string.Join(';', tags.ToArray().Select(static tag => $"{tag.Key}={tag.Value}")))));
		listener.Start();
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		_ = await host.DecideAsync(approvalId).ConfigureAwait(true);

		string line = Assert.Single(log.Warnings);
		Assert.Contains(ChatTestHost.TENANT, line, StringComparison.Ordinal);
		Assert.Contains(ChatTestHost.USER, line, StringComparison.Ordinal);
		Assert.Contains(approvalId, line, StringComparison.Ordinal);
		Assert.DoesNotContain("Alice Example", line, StringComparison.Ordinal);
		Assert.Equal([(1L, "provider=Slack;outcome=NotLinked")], measured);
	}

	private static async Task AssertRefusedAsync(ChatTestHost host, WorkflowChatDecisionOutcome expected)
	{
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		WorkflowChatDecision decision = await host.DecideAsync(approvalId).ConfigureAwait(true);

		Assert.Equal(new WorkflowChatDecision(expected), decision);
		Assert.Empty(host.Store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await host.Store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	private sealed class CapturedLog : ILoggerProvider, ILogger
	{
		public ConcurrentQueue<string> Warnings { get; } = new();

		public ILogger CreateLogger(string categoryName)
			=> categoryName.StartsWith("GoldBull.Workflow.Api.Chat", StringComparison.Ordinal) ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel >= LogLevel.Warning)
			{
				Warnings.Enqueue(formatter(state, exception));
			}
		}

		public void Dispose()
		{
		}
	}
}
