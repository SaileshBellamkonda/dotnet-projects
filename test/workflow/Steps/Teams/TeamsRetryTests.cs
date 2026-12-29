// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Covers that a Teams step sends a write again only when the service refused it for its rate.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsRetryTests
{
	private const string NO_WAIT = "Retry-After: 0";

	private static readonly DateTimeOffset _now = new(2026, 3, 4, 9, 0, 0, TimeSpan.Zero);

	private static readonly string _token = TeamsStepsServer.Reply("200 OK", TeamsReplies.Token(TeamsConnectionHost.ACCESS_TOKEN));

	private static readonly string _posted = TeamsStepsServer.Reply("201 Created", TeamsReplies.POSTED);

	private static readonly string _accepted = TeamsStepsServer.Reply("202 Accepted", string.Empty);

	[Theory]
	[InlineData("teamsbot")]
	[InlineData("teamswebhook")]
	public void AParser_ReadsTheDelayOfARefusalForTheRate(string type)
	{
		using ServiceProvider provider = Services();
		IRateLimitHintParser parser = Parser(provider, type);
		using HttpResponseMessage seconds = Response(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromSeconds(30)));
		using HttpResponseMessage date = Response(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(_now.AddMinutes(2)));

		Assert.True(parser.TryGetRetryDelay(seconds, _now, out TimeSpan first));
		Assert.Equal(TimeSpan.FromSeconds(30), first);
		Assert.True(parser.TryGetRetryDelay(date, _now, out TimeSpan second));
		Assert.Equal(TimeSpan.FromMinutes(2), second);
	}

	// A parser that answers for an accepted request would have the connection send a write again.
	[Theory]
	[InlineData("teamsbot", HttpStatusCode.OK, true)]
	[InlineData("teamsbot", HttpStatusCode.Forbidden, true)]
	[InlineData("teamsbot", HttpStatusCode.TooManyRequests, false)]
	[InlineData("teamswebhook", HttpStatusCode.Accepted, true)]
	[InlineData("teamswebhook", HttpStatusCode.Forbidden, true)]
	[InlineData("teamswebhook", HttpStatusCode.TooManyRequests, false)]
	public void AParser_AnswersForNothingElse(string type, HttpStatusCode status, bool withHeader)
	{
		using ServiceProvider provider = Services();
		using HttpResponseMessage response = Response(status, withHeader ? new RetryConditionHeaderValue(TimeSpan.FromSeconds(30)) : null);

		Assert.False(Parser(provider, type).TryGetRetryDelay(response, _now, out _));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ARefusalPastTheTimeLimit_FailsWithTheDelay(bool webhook)
	{
		using TeamsStepsHost host = new(TeamsReplies.Refused("TooManyRequests"), HttpStatusCode.TooManyRequests) { RetryAfter = TimeSpan.FromHours(1) };
		Func<Task> run = webhook ? () => host.PostCardAsync() : () => host.PostAsync();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(run).ConfigureAwait(true);

		Assert.Equal("3600", failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS]?.ToString());
		Assert.Equal(FailureCategory.Transient, failure.FailureDetails?.Category);
	}

	[Fact]
	public async Task APostRefusedForTheRate_IsSentAgain()
	{
		using TeamsStepsServer server = new(_token, TeamsStepsServer.Reply("429 Too Many Requests", string.Empty, NO_WAIT), _posted);
		using TeamsConnectionHost host = new(server.Address);

		TeamsPostMessageResultV1 result = await host.PostAsync().ConfigureAwait(true);

		Assert.Equal(TeamsReplies.ACTIVITY_ID, result.ActivityId);
		Assert.Equal(2, Posts(server));
	}

	[Theory]
	[InlineData("200 OK", """{"id":"1500000000000"}""")]
	[InlineData("403 Forbidden", """{"error":{"code":"Forbidden","message":"No."}}""")]
	[InlineData("500 Internal Server Error", "")]
	public async Task AnyOtherAnswerToAPost_IsNotSentAgain(string status, string body)
	{
		using TeamsStepsServer server = new(_token, TeamsStepsServer.Reply(status, body, NO_WAIT));
		using TeamsConnectionHost host = new(server.Address);

		Exception? failure = await Record.ExceptionAsync(host.PostAsync).ConfigureAwait(true);

		Assert.True(failure is null or StepFailureException, failure?.ToString());
		Assert.Equal(1, Posts(server));
	}

	[Fact]
	public async Task APostWithoutAnAnswer_FailsAndIsNotSentAgain()
	{
		using TeamsStepsServer server = new(_token, null);
		using TeamsConnectionHost host = new(server.Address, ("Connections:bot:Timeout", "00:00:02"));

		await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		Assert.Equal(1, Posts(server));
	}

	[Fact]
	public async Task AWebhookCardRefusedForTheRate_IsSentAgain()
	{
		using TeamsStepsServer server = new(TeamsStepsServer.Reply("429 Too Many Requests", string.Empty, NO_WAIT), _accepted);
		using TeamsConnectionHost host = new(server.Address);

		TeamsPostWebhookCardResultV1 result = await host.PostCardAsync().ConfigureAwait(true);

		Assert.Equal(202, result.StatusCode);
		Assert.Equal(2, server.Requests.Count);

		// The webhook is its whole address, the query with the signature included
		Assert.All(server.Requests, static line => Assert.Equal($"POST /api/{TeamsConnectionHost.WEBHOOK_PATH} HTTP/1.1", line));
	}

	[Theory]
	[InlineData("202 Accepted")]
	[InlineData("500 Internal Server Error")]
	public async Task AnyOtherAnswerToAWebhookCard_IsNotSentAgain(string status)
	{
		using TeamsStepsServer server = new(TeamsStepsServer.Reply(status, string.Empty, NO_WAIT));
		using TeamsConnectionHost host = new(server.Address);

		Exception? failure = await Record.ExceptionAsync(host.PostCardAsync).ConfigureAwait(true);

		Assert.True(failure is null or StepFailureException, failure?.ToString());
		Assert.Single(server.Requests);
	}

	private static int Posts(TeamsStepsServer server) => server.Requests.Count(static line => line.Contains("/v3/conversations/", StringComparison.Ordinal));

	private static HttpResponseMessage Response(HttpStatusCode status, RetryConditionHeaderValue? retryAfter)
	{
		HttpResponseMessage response = new(status);
		response.Headers.RetryAfter = retryAfter;
		return response;
	}

	private static IRateLimitHintParser Parser(ServiceProvider provider, string type)
		=> Assert.Single(provider.GetServices<IRateLimitHintParser>(), parser => parser.ConnectionType == type);

	private static ServiceProvider Services()
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		new RecordingStepWorkerBuilder(services).AddTeamsSteps();
		return services.BuildServiceProvider();
	}
}
