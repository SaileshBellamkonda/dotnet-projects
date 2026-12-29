// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Covers that a secret of the connection, sent back by the service, never leaves a Slack step.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackRedactionTests
{
	private const string TOKEN = SlackConnectionHost.TOKEN;

	private const string SIGNING = SlackConnectionHost.SIGNING;

	private const string ECHO_HEADER = $"X-Echo: {TOKEN} {SIGNING}";

	private const string REDACTED = "[redacted]";

	[Fact]
	public async Task ASecretInAFoundUser_IsRedactedInTheResult()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", SlackReplies.User($"{TOKEN} {SIGNING}", teamId: TOKEN), ECHO_HEADER));
		using SlackConnectionHost host = new(server.Address);

		SlackFindUserResultV1 result = await host.FindAsync().ConfigureAwait(true);

		AssertHidden(JsonSerializer.Serialize(result));
		Assert.Equal($"{REDACTED} {REDACTED}", result.Name);
		Assert.Equal(REDACTED, result.TeamId);
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ASecretInAPostedMessage_IsRedactedInTheResult()
	{
		string reply = $$"""{"ok":true,"channel":"{{TOKEN}}","ts":"{{SIGNING}}"}""";
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", reply, ECHO_HEADER));
		using SlackConnectionHost host = new(server.Address);

		SlackPostMessageResultV1 result = await host.PostAsync().ConfigureAwait(true);

		Assert.Equal(REDACTED, result.Channel);
		Assert.Equal(REDACTED, result.Timestamp);
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ASecretInAnErrorCode_IsRedactedInTheFailureAndTheLog()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", SlackReplies.Refused($"bad {TOKEN} {SIGNING}"), ECHO_HEADER));
		using SlackConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(REDACTED, failure.Message, StringComparison.Ordinal);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ASecretInAnErrorAnswer_IsNotInTheFailureOrTheLog()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("500 Internal Server Error", $"got {TOKEN} {SIGNING}", ECHO_HEADER));
		using SlackConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		AssertHidden(failure);
		AssertNotLogged(host);
	}

	// The HTTP client quotes a header line it cannot read, which the service can fill with what it was sent.
	[Theory]
	[InlineData(TOKEN)]
	[InlineData(SIGNING)]
	public async Task ASecretInAFailureOfTheTransport_IsRedacted(string echoed)
	{
		using SlackStepsServer server = new($"HTTP/1.1 200 OK\r\nBad Header {echoed}\r\n\r\n");
		using SlackConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	private static void AssertHidden(string text)
	{
		Assert.DoesNotContain(TOKEN, text, StringComparison.Ordinal);
		Assert.DoesNotContain(SIGNING, text, StringComparison.Ordinal);
	}

	// The failure details are what the history keeps, and ToString shows the inner exceptions.
	private static void AssertHidden(StepFailureException failure)
	{
		AssertHidden(failure.ToString());
		AssertHidden(JsonSerializer.Serialize(failure.FailureDetails));
	}

	private static void AssertNotLogged(SlackConnectionHost host)
	{
		foreach (string entry in host.Logs)
		{
			AssertHidden(entry);
		}
	}
}
