// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Covers how the Slack steps fail, and the bounds of what they take from an answer.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackFailureTests
{
	// Slack refuses with status 200, so the status alone says nothing.
	[Fact]
	public async Task ARefusedPost_FailsWithTheErrorCodeOfSlack()
	{
		using SlackStepsHost host = new(SlackReplies.Refused("channel_not_found"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains("channel_not_found", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task ARefusedUpdate_FailsWithTheErrorCodeOfSlack()
	{
		using SlackStepsHost host = new(SlackReplies.Refused("cant_update_message"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.UpdateAsync()).ConfigureAwait(true);

		Assert.Contains("cant_update_message", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task AnUnknownAddress_FailsWithTheErrorCodeOfSlack()
	{
		using SlackStepsHost host = new(SlackReplies.Refused("users_not_found"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.FindAsync()).ConfigureAwait(true);

		Assert.Contains("users_not_found", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("<html>proxy</html>")]
	[InlineData("{}")]
	[InlineData("""{"ok":true}""")]
	public async Task AnAnswerWithoutWhatTheResultNeeds_Fails(string reply)
	{
		using SlackStepsHost host = new(reply);

		await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);
	}

	[Fact]
	public async Task ARefusalForTheRate_FailsWithTheDelayOfSlack()
	{
		using SlackStepsHost host = new(SlackReplies.Refused("ratelimited")) { Status = HttpStatusCode.TooManyRequests, RetryAfter = TimeSpan.FromSeconds(30) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Equal("30", failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS]);
		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	public async Task AServerError_FailsWithTheStatusAndNoDelay(HttpStatusCode status)
	{
		using SlackStepsHost host = new("<html>unavailable</html>") { Status = status };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains(((int)status).ToString(CultureInfo.InvariantCulture), failure.Message, StringComparison.Ordinal);
		AssertNoDelay(failure);
		Assert.Single(host.Sent);
	}

	// The pipeline of a connection reports its time limit with this exception.
	[Fact]
	public async Task ATimeout_FailsTheStep()
	{
		using SlackStepsHost host = new() { Failure = new ConnectionException(SlackStepsHost.CONNECTION, ConnectionFailureReason.Timeout) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains(nameof(ConnectionFailureReason.Timeout), failure.Message, StringComparison.Ordinal);
		AssertNoDelay(failure);
		Assert.Single(host.Sent);
	}

	// A time limit of the client itself ends the request with this exception, not with the one of the pipeline.
	[Fact]
	public async Task ARequestThatTheClientGivesUp_FailsAsATimeoutAndIsLogged()
	{
		using SlackStepsHost host = new() { Failure = new TaskCanceledException("late", new TimeoutException()) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains(nameof(ConnectionFailureReason.Timeout), failure.Message, StringComparison.Ordinal);
		Assert.Contains("Slack/PostMessage", Assert.Single(host.Logs), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ACancelledStep_IsNotReportedAsAFailure()
	{
		using CancellationTokenSource cancelled = CancellationTokenSource.CreateLinkedTokenSource(SlackStepsHost.Cancel);
		using SlackStepsHost host = new() { Failure = new OperationCanceledException(cancelled.Token) };
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.PostAsync(cancellationToken: cancelled.Token)).ConfigureAwait(true);
	}

	// The cut falls between the two halves of a surrogate pair, which must not leave one half behind.
	[Fact]
	public async Task ALongName_IsCutToTheBoundWithoutSplittingACharacter()
	{
		string name = new string('a', SlackLimits.MAX_TEXT_LENGTH - 1) + string.Concat(Enumerable.Repeat("\U0001F600", 5_000));
		using SlackStepsHost host = new(SlackReplies.User(name));

		SlackFindUserResultV1 result = await host.FindAsync().ConfigureAwait(true);

		Assert.NotNull(result.Name);
		Assert.InRange(result.Name.Length, 1, SlackLimits.MAX_TEXT_LENGTH);
		Assert.False(char.IsHighSurrogate(result.Name[^1]));
		Assert.StartsWith("aaaa", result.Name, StringComparison.Ordinal);
	}

	// The error code is text of the service too.
	[Fact]
	public async Task ALongErrorCode_IsCutInTheFailure()
	{
		using SlackStepsHost host = new(SlackReplies.Refused(new string('x', 100_000)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains("xxxx", failure.Message, StringComparison.Ordinal);
		Assert.InRange(failure.Message.Length, 1, SlackLimits.MAX_TEXT_LENGTH * 2);
	}

	[Theory]
	[InlineData(" ", SlackReplies.UPDATED_TIMESTAMP)]
	[InlineData(SlackReplies.CHANNEL, "")]
	public async Task AnUpdateWithoutItsMessage_SendsNothing(string channel, string timestamp)
	{
		using SlackStepsHost host = new(SlackReplies.UPDATED);

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.UpdateAsync(new SlackUpdateMessageRequestV1(SlackStepsHost.CONNECTION, channel, timestamp, "text"))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ASearchWithoutAnAddress_SendsNothing()
	{
		using SlackStepsHost host = new(SlackReplies.User());

		await Assert.ThrowsAsync<StepFailureException>(() => host.FindAsync(" ")).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static void AssertNoDelay(StepFailureException failure)
		=> Assert.False(failure.FailureDetails?.Properties?.ContainsKey(WorkflowFailureProperties.RETRY_AFTER_SECONDS) == true);
}
