// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowStoreEndpointTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWithApprovals_OnAStoreThatKeepsNone_Is501_AndAppliesNothing()
	{
		// A store without the facet would apply the rest of the batch and drop the approvals.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint/approvals", UriKind.Relative),
			NewCheckpoint() with { Approvals = new WorkflowStoreApprovalChanges { Opened = [], Closed = ["approval-1"] } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
		Assert.Null(store.LastCheckpoint);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWithApprovals_ATransientStoreFailure_Is503()
	{
		// The approval route shares the plain route's translation: a transient failure is a 5xx on both.
		FakeApprovalWorkflowStore store = new() { StoreLeaseException = new TransientWorkflowStoreException("db down", "08006") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint/approvals", UriKind.Relative),
			NewCheckpoint() with { Approvals = new WorkflowStoreApprovalChanges { Opened = [], Closed = ["approval-1"] } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.NotNull(store.LastCheckpoint);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWithApprovals_AMisconfiguredStore_Is503()
	{
		FakeApprovalWorkflowStore store = new() { StoreLeaseException = new WorkflowStoreConfigurationException("relation does not exist", "42P01") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint/approvals", UriKind.Relative),
			NewCheckpoint() with { Approvals = new WorkflowStoreApprovalChanges { Opened = [], Closed = ["approval-1"] } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.NotNull(store.LastCheckpoint);
	}

	[Theory]
	[InlineData("/v1/api/default/store/approvals/query")]
	[InlineData("/v1/api/default/store/approvals/notices/claim")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApprovalRoutes_OnAStoreThatKeepsNone_Are501(string route)
	{
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		// One body satisfies both: each route ignores the members it does not declare.
		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri(route, UriKind.Relative),
			new ClaimApprovalNoticeRequest { ReceiveTimeout = TimeSpan.Zero },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_ADenyWithoutAReason_Is400_AndResolvesNothing(string? reason)
	{
		// Written as raw members: the SPI type cannot be built this way, and binding it would answer a 500.
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open("operations");
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/approvals/resolve", UriKind.Relative),
			new { approvalId, result = new { decision = "Deny", reason }, message = new { targetInstanceId = "inst-1", payload = "{}" } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_TheStoreContractsShape_ReachesTheStore()
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open("operations");
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/approvals/resolve", UriKind.Relative),
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approvalId,
				Result = new ApprovalResult(ApprovalDecision.Deny, "Change freeze"),
				DecidedBy = "alice",
				Message = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" },
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowStoreApprovalResolution resolution = Assert.Single(store.Resolutions);
		Assert.Equal(ApprovalDecision.Deny, resolution.Result.Decision);
		Assert.Equal("Change freeze", resolution.Result.Reason);
		Assert.Equal("alice", resolution.DecidedBy);
		Assert.Equal(WorkflowApprovalStatus.Denied, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Theory]
	[InlineData("ApprovalResolved")]
	[InlineData("approvalresolved")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_AnApprovalResult_Is400_AndEnqueuesNothing(string spelling)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		// The engine reads the discriminator without regard to case, so the refusal has to as well. The first message is
		// an ordinary one, which must not be queued either.
		WorkflowOutboundMessage result = ApprovalResultMessage();
		WorkflowOutboundMessage[] messages =
		[
			Queued(new EventRaisedRecord { EventId = -1, Name = "Approved" }),
			result with { Payload = result.Payload.Replace("\"ApprovalResolved\"", $"\"{spelling}\"", StringComparison.Ordinal) },
		];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Contains($"\"{spelling}\"", messages[1].Payload, StringComparison.Ordinal);
		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStep_WithAnApprovalResult_Is400_AndCompletesNothing()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/complete-step", UriKind.Relative),
			new StepCompletion { MessageId = "m-1", LockToken = "tok-1", Response = ApprovalResultMessage() },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastStepCompletion);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAndCompleteStep_OtherEngineMessages_StillPass()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowOutboundMessage[] messages = [Queued(new EventRaisedRecord { EventId = -1, Name = "ApprovalResolved" })];
		StepCompletion completion = new()
		{
			MessageId = "m-1",
			LockToken = "tok-1",
			Response = Queued(new StepCompletedRecord { EventId = -1, TaskScheduledId = 1 }),
		};

		using HttpResponseMessage sent = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage completed = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/complete-step", UriKind.Relative),
			completion,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
		Assert.Single(store.LastSentMessages!);
		Assert.Equal("m-1", store.LastStepCompletion!.MessageId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendRerunMessages_AnApprovalResult_Is400_AndEnqueuesNothing()
	{
		FakeWorkflowStore store = new() { CanReviveForRerun = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowOutboundMessage[] messages = [ApprovalResultMessage() with { RevivesForRerun = true }];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages/rerun", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendLimitMessages_AnApprovalResult_Is400_AndEnqueuesNothing()
	{
		FakeWorkflowStore store = new() { SupportsStepLimits = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowOutboundMessage[] messages = [ApprovalResultMessage() with { FairnessKey = "tenant-a" }];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages/limits", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}
}
