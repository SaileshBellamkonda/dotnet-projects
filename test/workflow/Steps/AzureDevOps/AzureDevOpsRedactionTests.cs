// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// A service can send a secret of its connection back, as it is or as the header held it. It leaves no result, no failure and no log.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsRedactionTests
{
	private const string TOKEN = AzureDevOpsConnectionHost.TOKEN;

	private const string BASIC = AzureDevOpsConnectionHost.BASIC;

	private const string ECHO_HEADER = $"X-Echo: {TOKEN}";

	private const string REDACTED = "[redacted]";

	[Theory]
	[InlineData(TOKEN)]
	[InlineData(BASIC)]
	public async Task ASecretInABody_IsRedactedInWhatAResultTakes(string echoed)
	{
		using AzureDevOpsStepsServer server = new(
			AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsReplies.Titled("see " + echoed), ECHO_HEADER));
		using AzureDevOpsConnectionHost host = new(server.Address);

		AzureDevOpsReply<PullRequestReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal($"see {REDACTED}", reply.Text(reply.Body.Title));
		AssertNotLogged(host);
	}

	// A secret that stands across the place of the cut is taken out before the text is cut.
	[Fact]
	public async Task ASecretAcrossTheCut_LeavesNoHalf()
	{
		using AzureDevOpsStepsServer server = new(
			AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsReplies.Titled(new string('x', 250) + TOKEN)));
		using AzureDevOpsConnectionHost host = new(server.Address);

		AzureDevOpsReply<PullRequestReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.DoesNotContain("zq9", reply.Text(reply.Body.Title), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("401 Unauthorized")]
	[InlineData("400 Bad Request")]
	[InlineData("500 Internal Server Error")]
	public async Task ASecretInAnErrorAnswer_IsRedactedInTheFailureAndTheLog(string status)
	{
		string body = $$"""{"message":"got {{TOKEN}} as Basic {{BASIC}}","typeKey":"{{TOKEN}}"}""";
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply(status, body, ECHO_HEADER));
		using AzureDevOpsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(REDACTED, failure.Message, StringComparison.Ordinal);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ASecretInASignInPage_IsNotQuoted()
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply(
			"203 Non-Authoritative Information", $"<html>{TOKEN} {BASIC}</html>", ECHO_HEADER));
		using AzureDevOpsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		AssertNotLogged(host);
	}

	// The HTTP client quotes a header line it cannot read, which the service can fill with what it was sent.
	[Fact]
	public async Task ASecretInAFailureOfTheTransport_IsRedacted()
	{
		using AzureDevOpsStepsServer server = new($"HTTP/1.1 200 OK\r\nBad Header {TOKEN}\r\n\r\n");
		using AzureDevOpsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	private static void AssertHidden(string text)
	{
		Assert.DoesNotContain(TOKEN, text, StringComparison.Ordinal);
		Assert.DoesNotContain(BASIC, text, StringComparison.Ordinal);
	}

	// The failure details are what the history keeps, and ToString shows the inner exceptions.
	private static void AssertHidden(StepFailureException failure)
	{
		AssertHidden(failure.ToString());
		AssertHidden(JsonSerializer.Serialize(failure.FailureDetails));
	}

	private static void AssertNotLogged(AzureDevOpsConnectionHost host)
	{
		foreach (string entry in host.Logs)
		{
			AssertHidden(entry);
		}
	}
}
