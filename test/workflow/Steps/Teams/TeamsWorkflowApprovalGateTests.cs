// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Steps.Teams.Internal;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Covers what the Teams approval gate posts and updates, and what it keeps of a card that could not be posted.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsWorkflowApprovalGateTests
{
	// The provider name that the unkeyed gate keeps its cards under.
	private const string PROVIDER = "teams";

	private static CancellationToken Cancel => TeamsGateHost.Cancel;

	[Fact]
	public async Task Open_OfABotRoute_PostsTheCardToTheConversation()
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request(group: "Operations");

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		TeamsCall call = Assert.Single(host.Calls);
		Assert.Equal(HttpMethod.Post, call.Method);
		Assert.Equal(TeamsGateHost.ACTIVITIES, call.Address.AbsoluteUri);
		Assert.Equal("message", call.Body["type"]?.GetValue<string>());
		Assert.Null(call.Body["text"]);
		Assert.True(JsonNode.DeepEquals(TeamsApprovalCard.Open(approval, TeamsGateHost.TASK_HUB), TeamsGateHost.CardOf(call)));
		Assert.Equal(["Teams/ApprovalGate"], host.ClientSteps);
	}

	// A description of a group without a route does not leave the deployment.
	[Fact]
	public async Task Open_OfAGroupWithoutARoute_PostsNothing()
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request(group: "finance");

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Empty(host.Calls);
		Assert.True(await host.Store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	[Fact]
	public async Task Open_WhenTheServiceRefuses_FailsAndTheNextDeliveryPosts()
	{
		using TeamsGateHost host = new() { OnCall = static () => Refuse(HttpStatusCode.Forbidden, "BotNotInConversationRoster") };
		WorkflowApprovalRequest approval = TeamsGateHost.Request();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Gate.OpenAsync(approval, Cancel)).ConfigureAwait(true);
		host.OnCall = null;
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Contains("BotNotInConversationRoster", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, host.CountOpen(approval.ApprovalId));
	}

	[Fact]
	public async Task Open_WhenCancelledWhilePosting_ReleasesTheReservation()
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
		using TeamsGateHost host = new()
		{
			OnCall = async () =>
			{
				await stop.CancelAsync().ConfigureAwait(false);
				throw new OperationCanceledException(stop.Token);
			},
		};
		WorkflowApprovalRequest approval = TeamsGateHost.Request();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Gate.OpenAsync(approval, stop.Token)).ConfigureAwait(true);

		Assert.True(await host.Store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	// Had the second delivery completed, its notice would be acknowledged and a failure of the first post would lose the card.
	[Fact]
	public async Task Open_WhileTheCardIsBeingPosted_FailsSoThatItIsDeliveredAgain()
	{
		TaskCompletionSource<(HttpStatusCode Status, string Body)?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using TeamsGateHost host = new() { OnCall = () => answer.Task };
		WorkflowApprovalRequest approval = TeamsGateHost.Request();
		Task first = host.Gate.OpenAsync(approval, Cancel);

		await Assert.ThrowsAsync<InvalidOperationException>(() => host.Gate.OpenAsync(approval, Cancel)).ConfigureAwait(true);
		answer.SetResult((HttpStatusCode.BadGateway, string.Empty));
		await Assert.ThrowsAsync<ConnectionException>(() => first).ConfigureAwait(true);
		host.OnCall = null;
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Equal(1, host.CountOpen(approval.ApprovalId));
		Assert.Equal(2, host.Calls.Count);
	}

	// A reservation can outlive its post, such as after the process that made it has stopped. The close of the approval waits for this delivery.
	[Fact]
	public async Task Open_OfAnApprovalThatHasEnded_DoesNotWaitForAnotherDelivery()
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request() with { ExpiresAt = DateTime.UtcNow.AddMinutes(-1) };
		Assert.True(await host.Store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Empty(host.Calls);
	}

	[Fact]
	public async Task Close_ReplacesTheCardAndForgetsIt()
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request();
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		WorkflowApproval ended = TeamsGateHost.Ended(approval);

		await host.Gate.CloseAsync(ended, Cancel).ConfigureAwait(true);
		await host.Gate.CloseAsync(ended, Cancel).ConfigureAwait(true);

		Assert.Equal([HttpMethod.Post, HttpMethod.Put], host.Calls.Select(static call => call.Method));
		Assert.Equal(TeamsGateHost.ACTIVITIES + "/1700000000000", host.Calls[1].Address.AbsoluteUri);
		Assert.True(JsonNode.DeepEquals(TeamsApprovalCard.Closed(ended), TeamsGateHost.CardOf(host.Calls[1])));
		Assert.Null(await host.Store.ReadAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	// The card is found by what was kept of it, not by the routes of the day it ends.
	[Fact]
	public async Task Close_AfterTheRouteIsGone_StillReplacesTheCard()
	{
		InMemoryWorkflowChatMessageStore store = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request();
		using (TeamsGateHost before = new(store))
		{
			await before.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		}

		using TeamsGateHost after = new(store, static options => options.TaskHub = TeamsGateHost.TASK_HUB);
		await after.Gate.CloseAsync(TeamsGateHost.Ended(approval), Cancel).ConfigureAwait(true);

		TeamsCall update = Assert.Single(after.Calls);
		Assert.Equal(HttpMethod.Put, update.Method);
		Assert.Equal(TeamsGateHost.ACTIVITIES + "/1700000000000", update.Address.AbsoluteUri);
	}

	// After a restart, or in another worker, there is no reference to the card.
	[Fact]
	public async Task Close_WithoutAReference_SendsNothing()
	{
		using TeamsGateHost host = new();

		await host.Gate.CloseAsync(TeamsGateHost.Ended(TeamsGateHost.Request()), Cancel).ConfigureAwait(true);

		Assert.Empty(host.Calls);
	}

	[Fact]
	public async Task Close_WhileTheCardIsBeingPosted_ClosesTheCardOncePosted()
	{
		TaskCompletionSource<(HttpStatusCode Status, string Body)?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using TeamsGateHost host = new() { OnCall = () => answer.Task };
		WorkflowApprovalRequest approval = TeamsGateHost.Request();
		Task opening = host.Gate.OpenAsync(approval, Cancel);

		await host.Gate.CloseAsync(TeamsGateHost.Ended(approval, WorkflowApprovalStatus.TimedOut), Cancel).ConfigureAwait(true);
		answer.SetResult(null);
		await opening.ConfigureAwait(true);

		Assert.Equal([HttpMethod.Post, HttpMethod.Put], host.Calls.Select(static call => call.Method));
		Assert.Contains("Approval closed", TeamsGateHost.CardOf(host.Calls[1]).ToJsonString(), StringComparison.Ordinal);
		Assert.Equal(0, host.CountOpen(approval.ApprovalId));
	}

	// Posting it again would show a second card, so the delivery is complete although the card cannot be followed.
	[Fact]
	public async Task Open_WhenTheReferenceCannotBeKept_CompletesWithOneCard()
	{
		ForgetfulStore store = new();
		using TeamsGateHost host = new(store);
		WorkflowApprovalRequest approval = TeamsGateHost.Request();

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Equal(1, host.CountOpen(approval.ApprovalId));
		Assert.Single(host.Calls);

		// A reservation left behind would fail every further delivery.
		Assert.True(await store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	[Fact]
	public async Task Open_WhenTheAnswerNamesNoMessage_CompletesAndPostsOnce()
	{
		using TeamsGateHost host = new() { OnCall = static () => Task.FromResult<(HttpStatusCode Status, string Body)?>((HttpStatusCode.OK, "{}")) };
		WorkflowApprovalRequest approval = TeamsGateHost.Request();

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		await host.Gate.CloseAsync(TeamsGateHost.Ended(approval), Cancel).ConfigureAwait(true);

		Assert.Single(host.Calls);
	}

	[Theory]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.Unauthorized)]
	public async Task Close_WhenTheServiceRefusesForNow_FailsAndTheNextDeliveryCloses(HttpStatusCode status)
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request();
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		host.OnCall = () => Refuse(status, "NotNow");

		await Assert.ThrowsAnyAsync<Exception>(() => host.Gate.CloseAsync(TeamsGateHost.Ended(approval), Cancel)).ConfigureAwait(true);
		host.OnCall = null;
		await host.Gate.CloseAsync(TeamsGateHost.Ended(approval), Cancel).ConfigureAwait(true);

		Assert.Equal(0, host.CountOpen(approval.ApprovalId));
	}

	// The message is gone, or the bot is no longer let into the conversation: trying again cannot change that.
	[Theory]
	[InlineData(HttpStatusCode.Forbidden, "BotNotInConversationRoster")]
	[InlineData(HttpStatusCode.NotFound, "ActivityNotFound")]
	[InlineData(HttpStatusCode.Gone, null)]
	public async Task Close_WhenTheCardCannotBeUpdatedAnyMore_GivesItUp(HttpStatusCode status, string? code)
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request();
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		host.OnCall = () => code is null
			? Task.FromResult<(HttpStatusCode Status, string Body)?>((status, string.Empty))
			: Refuse(status, code);

		await host.Gate.CloseAsync(TeamsGateHost.Ended(approval), Cancel).ConfigureAwait(true);

		Assert.Null(await host.Store.ReadAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	// A refused sign-in is mended in the configuration, so the card is kept until then.
	[Fact]
	public async Task Close_WhenTheSignInIsRefused_KeepsTheCard()
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request();
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		host.SignInFailure = new ConnectionException("bot", ConnectionFailureReason.Unauthorized) { StatusCode = 403 };

		await Assert.ThrowsAsync<ConnectionException>(() => host.Gate.CloseAsync(TeamsGateHost.Ended(approval), Cancel)).ConfigureAwait(true);

		Assert.NotNull(await host.Store.ReadAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	[Fact]
	public async Task Open_OfAWebhookRoute_PostsALinkToTheScreenOnce()
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request(group: "releases");

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		TeamsCall call = Assert.Single(host.Calls);
		Assert.Equal(TeamsGateHost.WEBHOOK_ADDRESS, call.Address.AbsoluteUri);
		JsonObject expected = TeamsApprovalCard.Link(approval, TeamsGateHost.TASK_HUB, new Uri(TeamsGateHost.SCREEN));
		Assert.True(JsonNode.DeepEquals(expected, TeamsGateHost.CardOf(call)));
		Assert.Equal(["Teams/ApprovalGate"], host.ClientSteps);
	}

	// A webhook card cannot be changed, so nothing more is posted about it.
	[Fact]
	public async Task Close_OfAWebhookRoute_SendsNothingAndForgetsTheCard()
	{
		using TeamsGateHost host = new();
		WorkflowApprovalRequest approval = TeamsGateHost.Request(group: "releases");
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		await host.Gate.CloseAsync(TeamsGateHost.Ended(approval), Cancel).ConfigureAwait(true);

		Assert.Single(host.Calls);
		Assert.True(await host.Store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("hook", TeamsGateHost.CONVERSATION, "teamsbot")]
	[InlineData("bot", null, "teamswebhook")]
	public async Task Open_OfARouteWithAConnectionOfTheOtherType_SendsNothing(string connection, string? conversation, string needed)
	{
		using TeamsGateHost host = new(configure: options =>
		{
			options.TaskHub = TeamsGateHost.TASK_HUB;
			options.ApprovalsScreenAddress = new Uri(TeamsGateHost.SCREEN);
			options.Routes["operations"] = new TeamsApprovalRoute { Connection = connection, ConversationId = conversation };
		});

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => host.Gate.OpenAsync(TeamsGateHost.Request(), Cancel)).ConfigureAwait(true);

		Assert.Contains(needed, failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Calls);
	}

	private static Task<(HttpStatusCode Status, string Body)?> Refuse(HttpStatusCode status, string code)
		=> Task.FromResult<(HttpStatusCode Status, string Body)?>((status, TeamsReplies.Refused(code)));

	/// <summary>A store that reserves and then cannot write.</summary>
	private sealed class ForgetfulStore : IWorkflowChatMessageStore
	{
		private readonly InMemoryWorkflowChatMessageStore _inner = new();

		public Task<bool> TryReserveAsync(string provider, string approvalId, CancellationToken cancellationToken = default)
			=> _inner.TryReserveAsync(provider, approvalId, cancellationToken);

		public Task<bool> SetAsync(string provider, string approvalId, string reference, CancellationToken cancellationToken = default)
			=> throw new IOException("The store is away.");

		public Task<string?> ReadAsync(string provider, string approvalId, CancellationToken cancellationToken = default)
			=> _inner.ReadAsync(provider, approvalId, cancellationToken);

		public Task RemoveAsync(string provider, string approvalId, CancellationToken cancellationToken = default)
			=> _inner.RemoveAsync(provider, approvalId, cancellationToken);
	}
}
