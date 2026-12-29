// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Covers how a Teams step fails when the service refuses a request, answers without a result or does not answer.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsFailureTests
{
	[Theory]
	[InlineData(HttpStatusCode.BadRequest, "BadSyntax")]
	[InlineData(HttpStatusCode.Forbidden, "ConversationBlockedByUser")]
	[InlineData(HttpStatusCode.NotFound, "ConversationNotFound")]
	public async Task ARefusal_FailsWithTheStatusAndTheCode(HttpStatusCode status, string code)
	{
		using TeamsStepsHost host = new(TeamsReplies.Refused(code), status);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains("Teams/PostMessage", failure.Message, StringComparison.Ordinal);
		Assert.Contains("'bot'", failure.Message, StringComparison.Ordinal);
		Assert.Contains(((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture), failure.Message, StringComparison.Ordinal);
		Assert.Contains(code, failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task ARefusalWithALongText_IsCut()
	{
		using TeamsStepsHost host = new(TeamsReplies.Refused(new string('c', 2000), new string('m', 2000)), HttpStatusCode.BadRequest);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.InRange(failure.Message.Length, 1, 800);
	}

	[Theory]
	[InlineData(HttpStatusCode.InternalServerError, "<html>an error page</html>")]
	[InlineData(HttpStatusCode.BadGateway, "")]
	public async Task AnErrorAnswerThatIsNotRead_FailsWithTheStatusAlone(HttpStatusCode status, string body)
	{
		using TeamsStepsHost host = new(body, status);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.DoesNotContain("<html>", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("""{"id":""}""")]
	[InlineData("not json")]
	public async Task AnAcceptedAnswerWithoutAnId_Fails(string body)
	{
		using TeamsStepsHost host = new(body);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains("'bot'", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARefusalOfAWebhook_FailsWithoutItsAddress()
	{
		using TeamsStepsHost host = new(TeamsReplies.Refused("WorkflowNotFound"), HttpStatusCode.NotFound);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostCardAsync()).ConfigureAwait(true);

		Assert.Contains("'releases'", failure.Message, StringComparison.Ordinal);
		Assert.Contains("404", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9signature", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("flows.example.test", failure.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AFailureOfTheTransport_FailsWithoutItsText(bool webhook)
	{
		using TeamsStepsHost host = new() { Failure = new HttpRequestException("the text of the transport") };
		Func<Task> run = webhook ? () => host.PostCardAsync() : () => host.PostAsync();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(run).ConfigureAwait(true);

		Assert.Contains(webhook ? "'releases'" : "'bot'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("the text of the transport", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ATimeout_FailsTheStepAsATimeoutAndIsLogged()
	{
		using TeamsStepsHost host = new() { Failure = new TaskCanceledException("late", new TimeoutException()) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PostAsync()).ConfigureAwait(true);

		Assert.Contains(nameof(ConnectionFailureReason.Timeout), failure.Message, StringComparison.Ordinal);
		Assert.Contains("Teams/PostMessage", Assert.Single(host.Logs), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ABotStepWithAWebhookConnection_FailsAndSendsNothing()
	{
		using TeamsStepsHost host = new();

		StepFailureException post = await Assert.ThrowsAsync<StepFailureException>(
			() => host.PostAsync(new(TeamsStepsHost.WEBHOOK, TeamsReplies.CONVERSATION, "text"))).ConfigureAwait(true);
		StepFailureException update = await Assert.ThrowsAsync<StepFailureException>(
			() => host.UpdateAsync(new(TeamsStepsHost.WEBHOOK, TeamsReplies.CONVERSATION, TeamsReplies.ACTIVITY_ID, "text"))).ConfigureAwait(true);

		Assert.Contains("'teamsbot'", post.Message, StringComparison.Ordinal);
		Assert.Contains("'teamsbot'", update.Message, StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task AWebhookStepWithABotConnection_FailsAndSendsNothing()
	{
		using TeamsStepsHost host = new();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.PostCardAsync(new(TeamsStepsHost.BOT, Text: "text"))).ConfigureAwait(true);

		Assert.Contains("'teamswebhook'", failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ACancellationOfTheCaller_StaysACancellation()
	{
		using CancellationTokenSource stop = new();
		await stop.CancelAsync().ConfigureAwait(true);
		using TeamsStepsHost host = new() { Failure = new OperationCanceledException(stop.Token) };

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.PostAsync(cancellationToken: stop.Token)).ConfigureAwait(true);
	}
}
