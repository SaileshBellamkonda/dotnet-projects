// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Covers what the Slack approval gate posts and updates, and what it keeps of a card that could not be posted.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackWorkflowApprovalGateTests
{
	// The provider name that the unkeyed gate keeps its cards under.
	private const string PROVIDER = "slack";

	private static CancellationToken Cancel => SlackGateHost.Cancel;

	[Fact]
	public async Task Open_PostsTheCardToTheChannelOfTheGroup()
	{
		using SlackGateHost host = new();
		WorkflowApprovalRequest approval = SlackGateHost.Request(group: "Operations");

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		SlackCall call = Assert.Single(host.Calls);
		Assert.Equal("chat.postMessage", call.Method);
		Assert.Equal(SlackGateHost.CHANNEL, call.Body["channel"]?.GetValue<string>());
		Assert.Equal("Approval requested", call.Body["text"]?.GetValue<string>());
		Assert.Equal("none", call.Body["parse"]?.GetValue<string>());
		Assert.False(call.Body["mrkdwn"]?.GetValue<bool>());
		Assert.False(call.Body["unfurl_links"]?.GetValue<bool>());
		Assert.False(call.Body["unfurl_media"]?.GetValue<bool>());
		JsonArray expected = SlackApprovalCard.Open(approval, SlackGateHost.TASK_HUB).Blocks;
		Assert.True(JsonNode.DeepEquals(expected, call.Body["blocks"]));
		Assert.Equal(["Slack/ApprovalGate"], host.ClientSteps);
	}

	// A description of a group without a route does not leave the deployment.
	[Fact]
	public async Task Open_OfAGroupWithoutARoute_PostsNothing()
	{
		using SlackGateHost host = new();
		WorkflowApprovalRequest approval = SlackGateHost.Request(group: "finance");

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Empty(host.Calls);
		Assert.True(await host.Store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	[Fact]
	public async Task Open_WhenSlackRefuses_FailsAndTheNextDeliveryPosts()
	{
		using SlackGateHost host = new() { OnCall = static () => Task.FromResult<string?>(SlackReplies.Refused("not_in_channel")) };
		WorkflowApprovalRequest approval = SlackGateHost.Request();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Gate.OpenAsync(approval, Cancel)).ConfigureAwait(true);
		host.OnCall = null;
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Contains("not_in_channel", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, host.CountOpen(approval.ApprovalId));
	}

	[Fact]
	public async Task Open_WhenCancelledWhilePosting_ReleasesTheReservation()
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
		using SlackGateHost host = new()
		{
			OnCall = async () =>
			{
				await stop.CancelAsync().ConfigureAwait(false);
				throw new OperationCanceledException(stop.Token);
			},
		};
		WorkflowApprovalRequest approval = SlackGateHost.Request();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Gate.OpenAsync(approval, stop.Token)).ConfigureAwait(true);

		Assert.True(await host.Store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	// Had the second delivery completed, its notice would be acknowledged and a failure of the first post would lose the card.
	[Fact]
	public async Task Open_WhileTheCardIsBeingPosted_FailsSoThatItIsDeliveredAgain()
	{
		TaskCompletionSource<string?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using SlackGateHost host = new() { OnCall = () => answer.Task };
		WorkflowApprovalRequest approval = SlackGateHost.Request();
		Task first = host.Gate.OpenAsync(approval, Cancel);

		await Assert.ThrowsAsync<InvalidOperationException>(() => host.Gate.OpenAsync(approval, Cancel)).ConfigureAwait(true);
		answer.SetResult(SlackReplies.Refused("internal_error"));
		await Assert.ThrowsAsync<StepFailureException>(() => first).ConfigureAwait(true);
		host.OnCall = null;
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Equal(1, host.CountOpen(approval.ApprovalId));
		Assert.Equal(2, host.Calls.Count);
	}

	// A reservation can outlive its post, such as after the process that made it has stopped. The close of the approval waits for this delivery.
	[Fact]
	public async Task Open_OfAnApprovalThatHasEnded_DoesNotWaitForAnotherDelivery()
	{
		using SlackGateHost host = new();
		WorkflowApprovalRequest approval = SlackGateHost.Request() with { ExpiresAt = DateTime.UtcNow.AddMinutes(-1) };
		Assert.True(await host.Store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Empty(host.Calls);
	}

	[Fact]
	public async Task Close_ReplacesTheCardAndForgetsIt()
	{
		using SlackGateHost host = new();
		WorkflowApprovalRequest approval = SlackGateHost.Request();
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		WorkflowApproval ended = SlackGateHost.Ended(approval);

		await host.Gate.CloseAsync(ended, Cancel).ConfigureAwait(true);
		await host.Gate.CloseAsync(ended, Cancel).ConfigureAwait(true);

		Assert.Equal(["chat.postMessage", "chat.update"], host.Calls.Select(static call => call.Method));
		JsonNode update = host.Calls[1].Body;
		Assert.Equal(SlackGateHost.CHANNEL, update["channel"]?.GetValue<string>());
		Assert.Equal("1700000000.000000", update["ts"]?.GetValue<string>());
		Assert.Equal("Approval approved", update["text"]?.GetValue<string>());
		Assert.Equal("none", update["parse"]?.GetValue<string>());
		Assert.True(JsonNode.DeepEquals(SlackApprovalCard.Closed(ended).Blocks, update["blocks"]));
		Assert.Null(await host.Store.ReadAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	// After a restart, or in another worker, there is no reference to the card.
	[Fact]
	public async Task Close_WithoutAReference_SendsNothing()
	{
		using SlackGateHost host = new();

		await host.Gate.CloseAsync(SlackGateHost.Ended(SlackGateHost.Request()), Cancel).ConfigureAwait(true);

		Assert.Empty(host.Calls);
	}

	[Fact]
	public async Task Close_WhileTheCardIsBeingPosted_ClosesTheCardOncePosted()
	{
		TaskCompletionSource<string?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using SlackGateHost host = new() { OnCall = () => answer.Task };
		WorkflowApprovalRequest approval = SlackGateHost.Request();
		Task opening = host.Gate.OpenAsync(approval, Cancel);

		await host.Gate.CloseAsync(SlackGateHost.Ended(approval, WorkflowApprovalStatus.TimedOut), Cancel).ConfigureAwait(true);
		answer.SetResult(null);
		await opening.ConfigureAwait(true);

		Assert.Equal(["chat.postMessage", "chat.update"], host.Calls.Select(static call => call.Method));
		Assert.Equal("Approval closed", host.Calls[1].Body["text"]?.GetValue<string>());
		Assert.Equal(0, host.CountOpen(approval.ApprovalId));
	}

	// Posting it again would show a second card, so the delivery is complete although the card cannot be followed.
	[Fact]
	public async Task Open_WhenTheReferenceCannotBeKept_CompletesWithOneCard()
	{
		ForgetfulStore store = new();
		using SlackGateHost host = new(store);
		WorkflowApprovalRequest approval = SlackGateHost.Request();

		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);

		Assert.Equal(1, host.CountOpen(approval.ApprovalId));
		Assert.Single(host.Calls);

		// A reservation left behind would fail every further delivery.
		Assert.True(await store.TryReserveAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

	[Fact]
	public async Task Close_WhenSlackRefusesForNow_FailsAndTheNextDeliveryCloses()
	{
		using SlackGateHost host = new();
		WorkflowApprovalRequest approval = SlackGateHost.Request();
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		host.OnCall = static () => Task.FromResult<string?>(SlackReplies.Refused("internal_error"));

		await Assert.ThrowsAsync<StepFailureException>(() => host.Gate.CloseAsync(SlackGateHost.Ended(approval), Cancel)).ConfigureAwait(true);
		host.OnCall = null;
		await host.Gate.CloseAsync(SlackGateHost.Ended(approval), Cancel).ConfigureAwait(true);

		Assert.Equal(0, host.CountOpen(approval.ApprovalId));
	}

	// Trying again cannot bring the message back.
	[Theory]
	[InlineData("message_not_found")]
	[InlineData("channel_not_found")]
	[InlineData("cant_update_message")]
	[InlineData("is_archived")]
	[InlineData("edit_window_closed")]
	public async Task Close_WhenTheCardCannotBeUpdatedAnyMore_GivesItUp(string error)
	{
		using SlackGateHost host = new();
		WorkflowApprovalRequest approval = SlackGateHost.Request();
		await host.Gate.OpenAsync(approval, Cancel).ConfigureAwait(true);
		host.OnCall = () => Task.FromResult<string?>(SlackReplies.Refused(error));

		await host.Gate.CloseAsync(SlackGateHost.Ended(approval), Cancel).ConfigureAwait(true);

		Assert.Null(await host.Store.ReadAsync(PROVIDER, approval.ApprovalId, Cancel).ConfigureAwait(true));
	}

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
