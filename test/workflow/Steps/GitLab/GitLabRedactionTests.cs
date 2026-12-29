// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using GoldBull.Workflow.Steps.GitLab.Internal;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// A service can send a secret of its connection back. It leaves no result, no failure and no log, whether the connection sends the token as a
/// bearer token or in <c>PRIVATE-TOKEN</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabRedactionTests
{
	private const string TOKEN = GitLabConnectionHost.TOKEN;

	private const string ECHO_HEADER = $"X-Echo: {TOKEN}";

	private const string REDACTED = "[redacted]";

	[Theory]
	[InlineData("Bearer")]
	[InlineData("ApiKey")]
	public async Task ASecretInABody_IsRedactedInWhatAResultTakes(string kind)
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", GitLabReplies.Titled($"see {TOKEN}"), ECHO_HEADER));
		using GitLabConnectionHost host = Host(server, kind);

		GitLabReply<IssueReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal($"see {REDACTED}", reply.Text(reply.Body.Title));
		AssertNotLogged(host);
	}

	// A secret that stands across the place of the cut is taken out before the text is cut.
	[Fact]
	public async Task ASecretAcrossTheCut_LeavesNoHalf()
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", GitLabReplies.Titled(new string('x', 250) + TOKEN)));
		using GitLabConnectionHost host = new(server.Address);

		GitLabReply<IssueReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.DoesNotContain("zq9", reply.Text(reply.Body.Title), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Bearer", "401 Unauthorized")]
	[InlineData("ApiKey", "401 Unauthorized")]
	[InlineData("ApiKey", "422 Unprocessable Entity")]
	[InlineData("ApiKey", "500 Internal Server Error")]
	public async Task ASecretInAnErrorAnswer_IsRedactedInTheFailureAndTheLog(string kind, string status)
	{
		string body = $$"""{"message":{"{{TOKEN}}":["got {{TOKEN}}"]},"error":"bad {{TOKEN}}","error_description":"{{TOKEN}}"}""";
		using GitLabStepsServer server = new(GitLabStepsServer.Reply(status, body, ECHO_HEADER));
		using GitLabConnectionHost host = Host(server, kind);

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
		using GitLabStepsServer server = new($"HTTP/1.1 200 OK\r\nBad Header {TOKEN}\r\n\r\n");
		using GitLabConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	private static GitLabConnectionHost Host(GitLabStepsServer server, string kind)
		=> kind == "Bearer"
			? new GitLabConnectionHost(server.Address)
			: new GitLabConnectionHost(
				server.Address, ("Auth:Kind", kind), ("Auth:Header", "PRIVATE-TOKEN"), ("Auth:Key", "secret:config:Keys:token"));

	private static void AssertHidden(string text) => Assert.DoesNotContain(TOKEN, text, StringComparison.Ordinal);

	// The failure details are what the history keeps, and ToString shows the inner exceptions.
	private static void AssertHidden(StepFailureException failure)
	{
		AssertHidden(failure.ToString());
		AssertHidden(JsonSerializer.Serialize(failure.FailureDetails));
	}

	private static void AssertNotLogged(GitLabConnectionHost host)
	{
		foreach (string entry in host.Logs)
		{
			AssertHidden(entry);
		}
	}
}
