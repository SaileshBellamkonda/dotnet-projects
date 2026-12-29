// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// The issue steps over the real connection services. For a GitHub App the step asks <c>GET /app</c> which app and bot it is, and counts an item
/// that a bot made through that app: <c>performed_via_github_app</c> names the app, and the account is <c>{slug}[bot]</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubIssueConnectionTests
{
	private const string THE_APP = """{"id":7001,"client_id":"Iv23liABC","slug":"deploy-helper"}""";

	private static string App => GitHubStepsServer.Reply("200 OK", THE_APP);

	private static string Created => GitHubStepsServer.Reply("201 Created", GitHubItems.Issue(1347).ToJsonString());

	[Theory]
	[InlineData("deploy-helper[bot]", "Bot", GitHubItems.APP, true)]
	[InlineData("renamed-helper[bot]", "Bot", GitHubItems.APP, true)]
	[InlineData("deploy-helper[bot]", "Bot", null, true)]
	[InlineData("other-app[bot]", "Bot", 8002L, false)]
	[InlineData("other-app[bot]", "Bot", null, false)]
	[InlineData("octocat", "User", GitHubItems.APP, false)]
	[InlineData("deploy-helper[bot]", "User", null, false)]
	public async Task AnApp_CountsWhatItsBotMade(string login, string type, long? app, bool counts)
	{
		string list = GitHubItems.List(GitHubItems.Issue(1, GitHubItems.Mark(), GitHubItems.User(GitHubItems.OTHER, login, type), app));
		using GitHubStepsServer server = new(App, GitHubApp.Token(), GitHubStepsServer.Reply("200 OK", list), Created);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		GitHubCreateIssueResultV1 result = await CreateAsync(host).ConfigureAwait(true);

		Assert.Equal(counts, result.AlreadyExisted);
		Assert.Equal(counts ? 3 : 4, server.Requests.Count);
	}

	// GET /app is asked with the signed token of the app, by every run.
	[Fact]
	public async Task TheApp_IsAskedForByEveryRun()
	{
		using GitHubStepsServer server = new(App, GitHubApp.Token(), GitHubStepsServer.Reply("200 OK", "[]"), Created, App, GitHubStepsServer.Reply("200 OK", "[]"), Created);
		using GitHubConnectionHost host = GitHubApp.Host(server);

		await CreateAsync(host).ConfigureAwait(true);
		await CreateAsync(host).ConfigureAwait(true);

		Assert.Equal("GET /app HTTP/1.1", server.Requests.First());
		Assert.True(GitHubApp.IsSigned(GitHubApp.Bearer(server.Messages.First())!));
		Assert.Equal(2, server.Requests.Count(static request => request.StartsWith("GET /app ", StringComparison.Ordinal)));
		Assert.DoesNotContain(server.Requests, static request => request.Contains("creator=", StringComparison.Ordinal));
		Assert.DoesNotContain(server.Requests, static request => request.StartsWith("GET /user", StringComparison.Ordinal));
	}

	[Fact]
	public async Task AnAppThatCannotBeAsked_FailsBeforeAnythingIsCreated()
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("401 Unauthorized", """{"message":"zq9 said"}"""));
		using GitHubConnectionHost host = GitHubApp.Host(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host)).ConfigureAwait(true);

		Assert.Contains("who it is", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		Assert.Single(server.Requests);
	}

	// The second run finds the issue of the other account, which it can only when it asks again who the connection is.
	[Fact]
	public async Task ATokenOfAnotherAccountBehindTheSameReference_IsSeen()
	{
		string theirs = GitHubItems.List(GitHubItems.Issue(2, GitHubItems.Mark(), GitHubItems.User(GitHubItems.OTHER, "hubot")));
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("200 OK", GitHubItems.Me), GitHubStepsServer.Reply("200 OK", "[]"), Created,
			GitHubStepsServer.Reply("200 OK", """{"login":"hubot","id":99,"type":"User"}"""), GitHubStepsServer.Reply("200 OK", theirs));
		using GitHubConnectionHost host = new(server.Address);
		await CreateAsync(host).ConfigureAwait(true);

		host.Configuration["Keys:token"] = "another-token";
		((Microsoft.Extensions.Configuration.IConfigurationRoot)host.Configuration).Reload();
		GitHubCreateIssueResultV1 result = await CreateAsync(host).ConfigureAwait(true);

		Assert.True(result.AlreadyExisted);
		Assert.Equal(5, server.Requests.Count);
	}

	// A write is not repeated after a server error, with or without a key.
	[Fact]
	public async Task ACreateAnsweredWithAServerError_IsSentOnce()
	{
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("200 OK", GitHubItems.Me), GitHubStepsServer.Reply("200 OK", "[]"),
			GitHubStepsServer.Reply("502 Bad Gateway", string.Empty), Created);
		using GitHubConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host)).ConfigureAwait(true);

		Assert.Equal(3, server.Requests.Count);
	}

	[Fact]
	public async Task ASecretInAnIssue_IsRedactedInTheResult()
	{
		const string TOKEN = GitHubConnectionHost.TOKEN;
		JsonObject issue = GitHubItems.Issue(1, $"body {TOKEN}");
		issue["title"] = $"title {TOKEN}";
		issue["html_url"] = $"https://github.com/{TOKEN}";
		issue["state"] = TOKEN;
		issue["labels"] = new JsonArray(new JsonObject { ["name"] = TOKEN });
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("200 OK", issue.ToJsonString(), $"X-Echo: {TOKEN}"));
		using GitHubConnectionHost host = new(server.Address);

		GitHubGetIssueResultV1 result = await host.Services.GetRequiredService<IGitHubSteps>().GetIssueV1Async(
			new("github", "o", "r", 1), GitHubStubHost.Context("GitHub/GetIssue"), GitHubConnectionHost.Cancel).ConfigureAwait(true);

		Assert.DoesNotContain(TOKEN, JsonSerializer.Serialize(result), StringComparison.Ordinal);
		Assert.Equal("title [redacted]", result.Title);
		Assert.Equal(["[redacted]"], result.Labels);
		Assert.DoesNotContain(host.Logs, static entry => entry.Contains(TOKEN, StringComparison.Ordinal));
	}

	private static Task<GitHubCreateIssueResultV1> CreateAsync(GitHubConnectionHost host)
		=> host.Services.GetRequiredService<IGitHubSteps>().CreateIssueV1Async(
			new("github", "octocat", "Hello-World", "Found a bug", IdempotencyKey: GitHubItems.KEY),
			GitHubStubHost.Context("GitHub/CreateIssue"), GitHubConnectionHost.Cancel);
}
