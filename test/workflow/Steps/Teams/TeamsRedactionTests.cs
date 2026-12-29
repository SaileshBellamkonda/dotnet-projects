// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Covers that a secret of a connection, sent back by the service, never leaves a Teams step.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsRedactionTests
{
	private const string SECRET = TeamsConnectionHost.CLIENT_SECRET;

	private const string ACCESS = TeamsConnectionHost.ACCESS_TOKEN;

	private const string SIGNATURE = TeamsConnectionHost.SIGNATURE;

	private const string ECHO_HEADER = $"X-Echo: {SECRET} {ACCESS} {SIGNATURE}";

	private const string REDACTED = "[redacted]";

	private static readonly string _token = TeamsStepsServer.Reply("200 OK", TeamsReplies.Token(ACCESS));

	[Fact]
	public async Task ASecretInTheIdOfAPostedMessage_IsRedactedInTheResult()
	{
		string reply = $$"""{"id":"{{SECRET}} {{ACCESS}}"}""";
		using TeamsStepsServer server = new(_token, TeamsStepsServer.Reply("201 Created", reply, ECHO_HEADER));
		using TeamsConnectionHost host = new(server.Address);

		TeamsPostMessageResultV1 result = await host.PostAsync().ConfigureAwait(true);

		AssertHidden(JsonSerializer.Serialize(result));
		Assert.Equal($"{REDACTED} {REDACTED}", result.ActivityId);
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ASecretInARefusal_IsRedactedInTheFailureAndTheLog()
	{
		string reply = TeamsReplies.Refused($"bad {SECRET}", $"got {ACCESS}");
		using TeamsStepsServer server = new(_token, TeamsStepsServer.Reply("403 Forbidden", reply, ECHO_HEADER));
		using TeamsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(REDACTED, failure.Message, StringComparison.Ordinal);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ASecretInAnErrorAnswer_IsNotInTheFailureOrTheLog()
	{
		using TeamsStepsServer server = new(_token, TeamsStepsServer.Reply("500 Internal Server Error", $"got {SECRET} {ACCESS}", ECHO_HEADER));
		using TeamsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		AssertHidden(failure);
		AssertNotLogged(host);
	}

	// The HTTP client quotes a header line it cannot read, which the service can fill with what it was sent.
	[Theory]
	[InlineData(SECRET)]
	[InlineData(ACCESS)]
	public async Task ASecretInAFailureOfTheTransport_IsRedacted(string echoed)
	{
		using TeamsStepsServer server = new(_token, $"HTTP/1.1 200 OK\r\nBad Header {echoed}\r\n\r\n");
		using TeamsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	// The address of a webhook is its credential.
	[Fact]
	public async Task TheAddressOfAWebhookInARefusal_IsRedactedInTheFailureAndTheLog()
	{
		string address = string.Empty;
		using TeamsStepsServer server = new(served =>
		{
			address = served + TeamsConnectionHost.WEBHOOK_PATH;
			return [TeamsStepsServer.Reply("400 Bad Request", TeamsReplies.Refused($"bad {address}", $"signature {SIGNATURE}"), $"X-Echo: {address}")];
		});
		using TeamsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostCardAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.DoesNotContain(address, failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(REDACTED, failure.Message, StringComparison.Ordinal);
		AssertNotLogged(host);
		Assert.All(host.Logs, entry => Assert.DoesNotContain(address, entry, StringComparison.Ordinal));
	}

	// For an address that is a secret the connection passes on no text of the transport at all.
	[Fact]
	public async Task TheSignatureInAFailureOfTheTransport_IsNotInTheFailureOrTheLog()
	{
		using TeamsStepsServer server = new($"HTTP/1.1 200 OK\r\nBad Header {SIGNATURE}\r\n\r\n");
		using TeamsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostCardAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains("'releases'", failure.Message, StringComparison.Ordinal);
		AssertNotLogged(host);
	}

	[Fact]
	public async Task AnAcceptedWebhookCard_GivesAndLogsNothingOfTheAnswer()
	{
		using TeamsStepsServer server = new(TeamsStepsServer.Reply("202 Accepted", $"got {SIGNATURE}", ECHO_HEADER));
		using TeamsConnectionHost host = new(server.Address);

		TeamsPostWebhookCardResultV1 result = await host.PostCardAsync().ConfigureAwait(true);

		AssertHidden(JsonSerializer.Serialize(result));
		AssertNotLogged(host);
	}

	private static void AssertHidden(string text)
	{
		Assert.DoesNotContain(SECRET, text, StringComparison.Ordinal);
		Assert.DoesNotContain(ACCESS, text, StringComparison.Ordinal);
		Assert.DoesNotContain(SIGNATURE, text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AWebhookThatCannotBeReached_IsNotNamedByItsAddress()
	{
		TeamsStepsServer server = new(_token);
		string address = server.Address;
		server.Dispose();
		using TeamsConnectionHost host = new(address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostCardAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.DoesNotContain(TeamsConnectionHost.WEBHOOK_PATH, failure.ToString(), StringComparison.Ordinal);
		AssertNotLogged(host);
		Assert.All(host.Logs, static entry => Assert.DoesNotContain(TeamsConnectionHost.WEBHOOK_PATH, entry, StringComparison.Ordinal));
	}

	// The failure details are what the history keeps, and ToString shows the inner exceptions.
	private static void AssertHidden(StepFailureException failure)
	{
		AssertHidden(failure.ToString());
		AssertHidden(JsonSerializer.Serialize(failure.FailureDetails));
	}

	private static void AssertNotLogged(TeamsConnectionHost host)
	{
		foreach (string entry in host.Logs)
		{
			AssertHidden(entry);
		}
	}
}
