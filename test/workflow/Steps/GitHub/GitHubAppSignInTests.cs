// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers the exchange of the authentication kind <c>GitHubApp</c>. GitHub asks for a JSON web token signed with RS256, whose <c>iss</c> is the app,
/// whose <c>iat</c> lies 60 seconds back for clocks that differ and whose <c>exp</c> is at most 10 minutes ahead, and answers with an installation
/// token.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubAppSignInTests
{
	private static string Issue => GitHubStepsServer.Reply("200 OK", GitHubReplies.ISSUE);

	[Fact]
	public async Task TheExchange_SendsATokenSignedByTheApp()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);
		long before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

		await host.ReadAsync().ConfigureAwait(true);

		string exchange = server.Messages.First();
		Assert.StartsWith("POST /app/installations/42/access_tokens HTTP/1.1\r\n", exchange, StringComparison.Ordinal);
		Assert.Contains("Accept: application/vnd.github+json", exchange, StringComparison.Ordinal);
		Assert.Contains("User-Agent: GoldBull.Workflow.Steps.GitHub", exchange, StringComparison.Ordinal);
		Assert.Contains("X-GitHub-Api-Version: 2026-03-10", exchange, StringComparison.Ordinal);

		string token = GitHubApp.Bearer(exchange)!;
		Assert.True(GitHubApp.IsSigned(token));
		Assert.Equal("RS256", GitHubApp.Part(token, 0).GetProperty("alg").GetString());
		Assert.Equal("JWT", GitHubApp.Part(token, 0).GetProperty("typ").GetString());

		JsonElement claims = GitHubApp.Part(token, 1);
		long issued = claims.GetProperty("iat").GetInt64();
		long expires = claims.GetProperty("exp").GetInt64();
		Assert.Equal(GitHubApp.APP_ID, claims.GetProperty("iss").GetString());
		Assert.InRange(issued, before - 61, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 59);
		Assert.InRange(expires - issued, 60, 600);
		Assert.True(expires > DateTimeOffset.UtcNow.ToUnixTimeSeconds());
	}

	[Fact]
	public async Task TheRequestOfTheStep_SignsInWithTheInstallationToken()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal(GitHubApp.FIRST_TOKEN, GitHubApp.Bearer(server.Messages.Last()));
	}

	[Fact]
	public async Task AKeyInPkcs8Form_IsReadToo()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server, settings: ("Keys:app", GitHubApp.Key.ExportPkcs8PrivateKeyPem()));

		await host.ReadAsync().ConfigureAwait(true);

		Assert.True(GitHubApp.IsSigned(GitHubApp.Bearer(server.Messages.First())!));
	}

	// GitHub changes the form of its tokens and asks clients to assume no length.
	[Fact]
	public async Task ALongToken_IsUsedAsItIs()
	{
		string token = "ghs_" + new string('a', 4000) + ".b-c";
		using GitHubStepsServer server = new(GitHubApp.Token(token), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal(token, GitHubApp.Bearer(server.Messages.Last()));
	}

	[Fact]
	public async Task TheToken_IsAskedForOnce()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		await host.ReadAsync().ConfigureAwait(true);
		await host.ReadAsync().ConfigureAwait(true);
		await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal(4, server.Requests.Count);
		Assert.Single(server.Requests, static request => request.Contains("access_tokens", StringComparison.Ordinal));
	}

	[Fact]
	public async Task RequestsAtTheSameTime_ShareOneExchange()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => host.ReadAsync())).ConfigureAwait(true);

		Assert.Single(server.Requests, static request => request.Contains("access_tokens", StringComparison.Ordinal));
	}

	// The token is replaced five minutes before it expires, so that no request is under way with an expired one.
	[Theory]
	[InlineData(54, 1)]
	[InlineData(56, 2)]
	public async Task ATokenThatIsAboutToExpire_IsReplaced(int minutesLater, int exchanges)
	{
		string next = exchanges == 2 ? GitHubApp.Token(GitHubApp.SECOND_TOKEN, TimeSpan.FromHours(2)) : Issue;
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue, next, Issue);
		ShiftedClock clock = new();
		using GitHubConnectionHost host = GitHubApp.Host(server, clock);

		await host.ReadAsync().ConfigureAwait(true);
		clock.Shift = TimeSpan.FromMinutes(minutesLater);
		await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal(exchanges, server.Requests.Count(static request => request.Contains("access_tokens", StringComparison.Ordinal)));
		Assert.Equal(exchanges == 2 ? GitHubApp.SECOND_TOKEN : GitHubApp.FIRST_TOKEN, GitHubApp.Bearer(server.Messages.Last()));
	}

	[Fact]
	public async Task ARejectedToken_IsReplacedOnceAndTheRequestSentAgain()
	{
		using GitHubStepsServer server = new(
			GitHubApp.Token(), GitHubStepsServer.Reply("401 Unauthorized", GitHubReplies.NOT_FOUND), GitHubApp.Token(GitHubApp.SECOND_TOKEN),
			GitHubStepsServer.Reply("201 Created", GitHubReplies.ISSUE));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		var reply = await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal(1347, reply.Body?.Number);
		Assert.Equal(4, server.Requests.Count);
		Assert.Equal(GitHubApp.SECOND_TOKEN, GitHubApp.Bearer(server.Messages.Last()));
	}

	[Fact]
	public async Task ASecondRejection_FailsTheStep()
	{
		string rejected = GitHubStepsServer.Reply("401 Unauthorized", """{"message":"Bad credentials"}""");
		using GitHubStepsServer server = new(GitHubApp.Token(), rejected, GitHubApp.Token(GitHubApp.SECOND_TOKEN), rejected);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Contains("401: Bad credentials", failure.Message, StringComparison.Ordinal);
		Assert.Equal(4, server.Requests.Count);
	}

	// A token belongs to its installation, so a changed connection asks for its own.
	[Fact]
	public async Task AChangedInstallation_GetsATokenOfItsOwn()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue, GitHubApp.Token(GitHubApp.SECOND_TOKEN), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		await host.ReadAsync().ConfigureAwait(true);
		host.Configuration["Connections:github:Auth:InstallationId"] = "43";
		await host.ReadAsync().ConfigureAwait(true);

		Assert.Contains("POST /app/installations/43/access_tokens HTTP/1.1", server.Requests);
		Assert.Equal(GitHubApp.SECOND_TOKEN, GitHubApp.Bearer(server.Messages.Last()));
	}

	[Theory]
	[InlineData("401 Unauthorized", """{"message":"A JSON web token could not be decoded"}""", "status 401")]
	[InlineData("404 Not Found", GitHubReplies.NOT_FOUND, "status 404")]
	[InlineData("500 Internal Server Error", "", "status 500")]
	[InlineData("201 Created", """{"expires_at":"2099-01-01T00:00:00Z"}""", "Rejected")]
	[InlineData("201 Created", """{"token":"abc"}""", "Rejected")]
	[InlineData("201 Created", """{"token":"a\r\nX-Other: 1","expires_at":"2099-01-01T00:00:00Z"}""", "Rejected")]
	[InlineData("201 Created", "<html></html>", "Rejected")]
	public async Task AnExchangeThatGivesNoToken_FailsTheStepWithoutItsRequest(string status, string body, string named)
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply(status, body));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Contains(named, failure.Message, StringComparison.Ordinal);
		Assert.All(server.Requests, static request => Assert.Contains("access_tokens", request, StringComparison.Ordinal));
	}

	// The log names the setting that is wrong and never its value.
	[Theory]
	[InlineData("Auth:AppId", "", "Auth:AppId")]
	[InlineData("Auth:InstallationId", "", "Auth:InstallationId")]
	[InlineData("Auth:InstallationId", "42/../../users", "Auth:InstallationId")]
	[InlineData("Auth:PrivateKey", "", "Auth:PrivateKey")]
	[InlineData("Auth:PrivateKey", "zq9writtenintheconfiguration", "Auth:PrivateKey")]
	[InlineData("Keys:app", "zq9notakey", "Auth:PrivateKey")]
	public async Task ASettingThatCannotBeUsed_FailsWithoutARequest(string setting, string value, string named)
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server, settings: (setting, value));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.ReadAsync).ConfigureAwait(true);

		Assert.Empty(server.Requests);
		Assert.Contains(host.Logs, entry => entry.Contains(named, StringComparison.Ordinal));
		Assert.DoesNotContain(host.Logs, static entry => entry.Contains("zq9", StringComparison.Ordinal));
		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
	}

	// A public key is a PEM that reads and cannot sign.
	[Fact]
	public async Task APublicKey_FailsWithoutARequest()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server, settings: ("Keys:app", GitHubApp.Key.ExportRSAPublicKeyPem()));

		await Assert.ThrowsAsync<StepFailureException>(host.ReadAsync).ConfigureAwait(true);

		Assert.Empty(server.Requests);
	}

	// The exchange obeys the address rules of the connection: the server is on the loopback address, which is closed here.
	[Fact]
	public async Task AnAddressThatTheConnectionDoesNotAllow_IsNotReached()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server, settings: ("Network:AllowLoopback", "false"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.ReadAsync).ConfigureAwait(true);

		Assert.Contains("AddressBlocked", failure.Message, StringComparison.Ordinal);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task ARedirectOfTheExchange_IsNotFollowed()
	{
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("307 Temporary Redirect", string.Empty, "Location: /elsewhere"), GitHubApp.Token(), Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		await Assert.ThrowsAsync<StepFailureException>(host.ReadAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task TheConnectionTest_SignsInAsTheApp()
	{
		using GitHubStepsServer server = new(GitHubApp.Token(), GitHubStepsServer.Reply("200 OK", "{}"));
		using GitHubConnectionHost host = GitHubApp.Host(server, settings: ("AllowedSteps:0", "Connections/Test"));
		ConnectionDefinition? connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("github", GitHubConnectionHost.Cancel).ConfigureAwait(true);
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>(), static tester => tester.Type == "github");

		ConnectionTestResult result = await tester.TestAsync(connection!, GitHubConnectionHost.Cancel).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(GitHubApp.FIRST_TOKEN, GitHubApp.Bearer(server.Messages.Last()));
	}

	// The connection services refuse an unknown kind when the host starts.
	[Fact]
	public void TheKind_IsKnownWhenTheHostStarts()
	{
		using GitHubStepsServer server = new(Issue);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		host.Services.GetRequiredService<IStartupValidator>().Validate();

		Assert.Single(host.Services.GetServices<IConnectionAuthenticator>(), static authenticator => authenticator.Kind == "GitHubApp");
	}
}
