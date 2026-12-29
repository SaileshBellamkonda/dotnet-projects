// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers <c>GitHub/CreatePullRequest</c> and <c>GetPullRequest</c>. GitHub keeps one open pull request for a pair of branches and narrows its list
/// with <c>head=owner:branch</c> and <c>base=branch</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubPullRequestStepTests
{
	private const string PULLS = "https://api.github.com/repos/octocat/Hello-World/pulls";

	private static StubReply Created => new(Pull(12).ToJsonString(), HttpStatusCode.Created);

	[Fact]
	public async Task APullRequest_IsLookedForAndThenOpened()
	{
		using GitHubStubHost host = new(new StubReply("[]"), Created);

		GitHubCreatePullRequestResultV1 result = await CreateAsync(host, Request(body: "Please")).ConfigureAwait(true);

		Assert.Equal((12, "https://github.com/octocat/Hello-World/pull/12", "open", false),
			(result.Number, result.Url, result.State, result.AlreadyExisted));
		Assert.Equal(PULLS + "?head=octocat%3Afeature%2Fone&base=main&state=open&per_page=100", host.Sent[0].Address.AbsoluteUri);
		SentRequest sent = host.Sent[1];
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(PULLS, sent.Address.AbsoluteUri);
		Assert.Equal("""{"title":"Change","head":"feature/one","base":"main","body":"Please","draft":false}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Theory]
	[InlineData("feature/one", "octocat")]
	[InlineData("feature/one", "Octocat")]
	[InlineData("someone:feature/one", "someone")]
	public async Task AnOpenPullRequestOfTheBranches_IsReturned(string head, string owner)
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.List(Pull(7, owner))), Created);

		GitHubCreatePullRequestResultV1 result = await CreateAsync(host, Request(head)).ConfigureAwait(true);

		Assert.True(result.AlreadyExisted);
		Assert.Equal(7, result.Number);
		Assert.Single(host.Sent);
	}

	// GitHub passes over a head filter it cannot read and then lists every open pull request, so each one is compared.
	[Theory]
	[InlineData("octocat", "feature/two", "main")]
	[InlineData("octocat", "Feature/one", "main")]
	[InlineData("someone", "feature/one", "main")]
	[InlineData("octocat", "feature/one", "release")]
	public async Task APullRequestOfOtherBranches_DoesNotCount(string owner, string branch, string baseBranch)
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.List(Pull(7, owner, branch, baseBranch))), Created);

		GitHubCreatePullRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(12, result.Number);
	}

	[Fact]
	public async Task ADraft_IsAskedFor()
	{
		using GitHubStubHost host = new(new StubReply("[]"), Created);

		await CreateAsync(host, Request() with { Draft = true }).ConfigureAwait(true);

		Assert.Equal("""{"title":"Change","head":"feature/one","base":"main","draft":true}""", host.Sent[1].Body);
	}

	[Theory]
	[InlineData("", "feature/one", "main")]
	[InlineData("Change", "", "main")]
	[InlineData("Change", "feature/one", " ")]
	public async Task AnUnusableInput_FailsWithoutARequest(string title, string head, string baseBranch)
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, new("github", "octocat", "Hello-World", title, head, baseBranch))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("""{"draft":true,"merged":false}""", true, false)]
	[InlineData("""{"draft":false,"merged":true}""", false, true)]
	[InlineData("""{"merged_at":"2026-01-02T03:04:05Z"}""", false, true)]
	public async Task APullRequest_IsRead(string state, bool draft, bool merged)
	{
		JsonObject pull = Pull(12);
		foreach (KeyValuePair<string, JsonNode?> member in JsonNode.Parse(state)!.AsObject())
		{
			pull[member.Key] = member.Value?.DeepClone();
		}

		using GitHubStubHost host = new(new StubReply(pull.ToJsonString()));

		GitHubGetPullRequestResultV1 result = await ReadAsync(host, 12).ConfigureAwait(true);

		Assert.Equal((12, "open", "Change"), (result.Number, result.State, result.Title));
		Assert.Equal((draft, merged), (result.IsDraft, result.IsMerged));
		Assert.Equal(("feature/one", "main"), (result.HeadBranch, result.BaseBranch));
		Assert.Equal(PULLS + "/12", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Fact]
	public async Task ANumberThatIsNotAboveZero_FailsWithoutARequest()
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, 0)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ASecretInAPullRequest_IsRedacted()
	{
		const string TOKEN = GitHubConnectionHost.TOKEN;
		JsonObject pull = Pull(12, "octocat", TOKEN, TOKEN);
		pull["title"] = TOKEN;
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("200 OK", pull.ToJsonString()));
		using GitHubConnectionHost host = new(server.Address);

		GitHubGetPullRequestResultV1 result = await host.Services.GetRequiredService<IGitHubSteps>().GetPullRequestV1Async(
			new("github", "o", "r", 12), GitHubStubHost.Context("GitHub/GetPullRequest"), GitHubConnectionHost.Cancel).ConfigureAwait(true);

		Assert.Equal(("[redacted]", "[redacted]", "[redacted]"), (result.Title, result.HeadBranch, result.BaseBranch));
	}

	private static JsonObject Pull(int number, string owner = "octocat", string branch = "feature/one", string baseBranch = "main")
		=> new()
		{
			["number"] = number,
			["html_url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/octocat/Hello-World/pull/{number}"),
			["state"] = "open",
			["title"] = "Change",
			["head"] = new JsonObject { ["label"] = $"{owner}:{branch}", ["ref"] = branch },
			["base"] = new JsonObject { ["ref"] = baseBranch },
		};

	private static GitHubCreatePullRequestRequestV1 Request(string head = "feature/one", string? body = null)
		=> new("github", "octocat", "Hello-World", "Change", head, "main", body);

	private static Task<GitHubCreatePullRequestResultV1> CreateAsync(GitHubStubHost host, GitHubCreatePullRequestRequestV1 request)
		=> host.Steps.CreatePullRequestV1Async(request, GitHubStubHost.Context("GitHub/CreatePullRequest"), GitHubStubHost.Cancel);

	private static Task<GitHubGetPullRequestResultV1> ReadAsync(GitHubStubHost host, long number)
		=> host.Steps.GetPullRequestV1Async(
			new("github", "octocat", "Hello-World", number), GitHubStubHost.Context("GitHub/GetPullRequest"), GitHubStubHost.Cancel);
}
