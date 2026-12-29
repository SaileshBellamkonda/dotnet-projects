// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// A server that repeats what a GitHub App connection holds and sends: the private key, the signed token of the exchange and the installation token.
/// None of them is in a result, a failure or the log.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubAppLeakTests
{
	private const string REDACTED = "[redacted]";

	[Fact]
	public async Task ARefusedExchange_KeepsWhatItSentAndWhatItGotOutOfTheFailureAndTheLog()
	{
		string echo = JsonSerializer.Serialize(GitHubApp.PrivateKey, TestJsonContext.Default.String);
		using GitHubStepsServer server = new(GitHubStepsServer.Reply(
			"401 Unauthorized", $$"""{"message":{{echo}},"token":"{{GitHubApp.FIRST_TOKEN}}"}""", $"X-Echo: {GitHubApp.FIRST_TOKEN}"));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		string signed = GitHubApp.Bearer(server.Messages.First())!;
		AssertHidden(failure, signed);
		AssertNotLogged(host, signed);
	}

	// The HTTP client quotes a header line it cannot read, which the service can fill with what it was sent.
	[Fact]
	public async Task AnUnreadableAnswerOfTheExchange_KeepsItsWordsOut()
	{
		using GitHubStepsServer server = new($"HTTP/1.1 201 Created\r\nBad Header {GitHubApp.FIRST_TOKEN}\r\n\r\n");
		using GitHubConnectionHost host = GitHubApp.Host(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		string signed = GitHubApp.Bearer(server.Messages.First())!;
		AssertHidden(failure, signed);
		AssertNotLogged(host, signed);
	}

	[Fact]
	public async Task TheInstallationToken_IsRedactedInWhatAResultTakes()
	{
		using GitHubStepsServer server = new(
			GitHubApp.Token(), GitHubStepsServer.Reply("200 OK", GitHubReplies.Titled($"see {GitHubApp.FIRST_TOKEN}")));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		var reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal($"see {REDACTED}", reply.Text(reply.Body.Title));
		AssertNotLogged(host);
	}

	[Fact]
	public async Task TheInstallationToken_IsRedactedInTheFailureAndTheLog()
	{
		using GitHubStepsServer server = new(
			GitHubApp.Token(),
			GitHubStepsServer.Reply("422 Unprocessable Entity", $$"""{"message":"got {{GitHubApp.FIRST_TOKEN}}"}"""));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.EndsWith($"422: got {REDACTED}", failure.Message, StringComparison.Ordinal);
		AssertHidden(failure);
		AssertNotLogged(host);
	}

	// Both tokens of a request that was sent again are secrets, the rejected one included.
	[Fact]
	public async Task TheRejectedAndTheNewToken_AreBothRedacted()
	{
		using GitHubStepsServer server = new(
			GitHubApp.Token(), GitHubStepsServer.Reply("401 Unauthorized", "{}"), GitHubApp.Token(GitHubApp.SECOND_TOKEN),
			GitHubStepsServer.Reply("200 OK", GitHubReplies.Titled($"{GitHubApp.FIRST_TOKEN} {GitHubApp.SECOND_TOKEN}")));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		var reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal($"{REDACTED} {REDACTED}", reply.Text(reply.Body.Title));
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ThePrivateKey_IsRedactedInWhatAResultTakes()
	{
		using GitHubStepsServer server = new(
			GitHubApp.Token(), GitHubStepsServer.Reply("200 OK", GitHubReplies.Titled(GitHubApp.PrivateKey)));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		var reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal(REDACTED, reply.Text(reply.Body.Title));
	}

	// Every log entry of the run, the ones of the connection services included.
	private static void AssertNotLogged(GitHubConnectionHost host, params string[] more)
	{
		foreach (string entry in host.Logs)
		{
			AssertHidden(entry, more);
		}
	}

	private static void AssertHidden(StepFailureException failure, params string[] more)
	{
		AssertHidden(failure.ToString(), more);
		AssertHidden(JsonSerializer.Serialize(failure.FailureDetails), more);
	}

	private static void AssertHidden(string text, params string[] more)
	{
		string keyLine = GitHubApp.PrivateKey.Split('\n')[1].Trim();
		foreach (string secret in (string[])[GitHubApp.FIRST_TOKEN, GitHubApp.SECOND_TOKEN, "PRIVATE KEY", keyLine, .. more])
		{
			Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
		}
	}
}
