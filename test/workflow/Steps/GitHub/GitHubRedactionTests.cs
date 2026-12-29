// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// A server that repeats the token of the connection in its body, in a header and in an error answer. What goes into a result, a failure or the log
/// holds <c>[redacted]</c> instead.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubRedactionTests
{
	private const string TOKEN = GitHubConnectionHost.TOKEN;

	private const string ECHO_HEADER = $"X-Echo: {TOKEN}";

	private const string REDACTED = "[redacted]";

	[Fact]
	public async Task ASecretInABody_IsRedactedInWhatAResultTakes()
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("200 OK", GitHubReplies.Titled($"see {TOKEN}"), ECHO_HEADER));
		using GitHubConnectionHost host = new(server.Address);

		var reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal($"see {REDACTED}", reply.Text(reply.Body.Title));
		AssertNotLogged(host);
	}

	// A secret that stands across the place of the cut is taken out before the text is cut.
	[Fact]
	public async Task ASecretAcrossTheCut_LeavesNoHalf()
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("200 OK", GitHubReplies.Titled(new string('x', 250) + TOKEN)));
		using GitHubConnectionHost host = new(server.Address);

		var reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.DoesNotContain("zq9", reply.Text(reply.Body.Title), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("401 Unauthorized")]
	[InlineData("422 Unprocessable Entity")]
	[InlineData("500 Internal Server Error")]
	public async Task ASecretInAnErrorAnswer_IsRedactedInTheFailureAndTheLog(string status)
	{
		string body = $$"""{"message":"bad {{TOKEN}}","errors":[{"field":"{{TOKEN}}","message":"got {{TOKEN}}"}]}""";
		using GitHubStepsServer server = new(GitHubStepsServer.Reply(status, body, ECHO_HEADER));
		using GitHubConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(REDACTED, failure.Message, StringComparison.Ordinal);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	// The HTTP client quotes a header line it cannot read, which the service can fill with what it was sent.
	[Fact]
	public async Task ASecretInAFailureOfTheTransport_IsRedacted()
	{
		using GitHubStepsServer server = new($"HTTP/1.1 200 OK\r\nBad Header {TOKEN}\r\n\r\n");
		using GitHubConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	private static void AssertHidden(string text) => Assert.DoesNotContain(TOKEN, text, StringComparison.Ordinal);

	// The failure details are what the history keeps, and ToString shows the inner exceptions.
	private static void AssertHidden(StepFailureException failure)
	{
		AssertHidden(failure.ToString());
		AssertHidden(JsonSerializer.Serialize(failure.FailureDetails));
	}

	private static void AssertNotLogged(GitHubConnectionHost host)
	{
		foreach (string entry in host.Logs)
		{
			AssertHidden(entry);
		}
	}
}
