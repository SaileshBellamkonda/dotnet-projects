// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers <c>GitLab/CreateMergeRequest</c> and <c>GetMergeRequest</c>. GitLab keeps one open merge request for a pair of branches and lists those
/// into a project with the ones from its forks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabMergeRequestStepTests
{
	private const string REQUESTS = "https://gitlab.com/api/v4/projects/group%2Fproject/merge_requests";

	private static StubReply Created => new(Merge(12).ToJsonString(), HttpStatusCode.Created);

	[Fact]
	public async Task AMergeRequest_IsLookedForAndThenOpened()
	{
		using GitLabStubHost host = new(new StubReply("[]"), Created);

		GitLabCreateMergeRequestResultV1 result = await CreateAsync(host, Request("Please")).ConfigureAwait(true);

		Assert.Equal((12, "https://gitlab.com/group/project/-/merge_requests/12", "opened", false),
			(result.Iid, result.Url, result.State, result.AlreadyExisted));
		Assert.Equal(
			REQUESTS + "?source_branch=feature%2Fone&target_branch=main&state=opened&scope=all&per_page=100", host.Sent[0].Address.AbsoluteUri);
		SentRequest sent = host.Sent[1];
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(REQUESTS, sent.Address.AbsoluteUri);
		Assert.Equal("""{"title":"Change","source_branch":"feature/one","target_branch":"main","description":"Please"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Fact]
	public async Task AnOpenMergeRequestOfTheBranches_IsReturned()
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.List(Merge(7))), Created);

		GitLabCreateMergeRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal((7, true), (result.Iid, result.AlreadyExisted));
		Assert.Single(host.Sent);
	}

	// A branch of the same name in a fork is not the branch of the project.
	[Theory]
	[InlineData("feature/two", "main", 42)]
	[InlineData("Feature/one", "main", 42)]
	[InlineData("feature/one", "release", 42)]
	[InlineData("feature/one", "main", 77)]
	public async Task AMergeRequestOfOtherBranchesOrFromAFork_DoesNotCount(string source, string target, int sourceProject)
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.List(Merge(7, source, target, sourceProject))), Created);

		GitLabCreateMergeRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal((12, false), (result.Iid, result.AlreadyExisted));
	}

	[Theory]
	[InlineData("", "feature/one", "main")]
	[InlineData("Change", "", "main")]
	[InlineData("Change", "feature/one", " ")]
	public async Task AnUnusableInput_FailsWithoutARequest(string title, string source, string target)
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, new("gitlab", "group/project", title, source, target))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("opened", false, false)]
	[InlineData("opened", true, false)]
	[InlineData("merged", false, true)]
	public async Task AMergeRequest_IsRead(string state, bool draft, bool merged)
	{
		JsonObject merge = Merge(12);
		merge["state"] = state;
		merge["draft"] = draft;
		using GitLabStubHost host = new(new StubReply(merge.ToJsonString()));

		GitLabGetMergeRequestResultV1 result = await ReadAsync(host, 12).ConfigureAwait(true);

		Assert.Equal((12, state, "Change"), (result.Iid, result.State, result.Title));
		Assert.Equal((draft, merged), (result.IsDraft, result.IsMerged));
		Assert.Equal(("feature/one", "main"), (result.SourceBranch, result.TargetBranch));
		Assert.Equal(REQUESTS + "/12", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Fact]
	public async Task ANumberThatIsNotAboveZero_FailsWithoutARequest()
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, 0)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ASecretInAMergeRequest_IsRedacted()
	{
		const string TOKEN = GitLabConnectionHost.TOKEN;
		JsonObject merge = Merge(12, TOKEN, TOKEN);
		merge["title"] = TOKEN;
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", merge.ToJsonString()));
		using GitLabConnectionHost host = new(server.Address);

		GitLabGetMergeRequestResultV1 result = await host.Services.GetRequiredService<IGitLabSteps>().GetMergeRequestV1Async(
			new("gitlab", "42", 12), GitLabStubHost.Context("GitLab/GetMergeRequest"), GitLabConnectionHost.Cancel).ConfigureAwait(true);

		Assert.Equal(("[redacted]", "[redacted]", "[redacted]"), (result.Title, result.SourceBranch, result.TargetBranch));
	}

	private static JsonObject Merge(int iid, string source = "feature/one", string target = "main", int sourceProject = 42)
		=> new()
		{
			["iid"] = iid,
			["web_url"] = string.Create(CultureInfo.InvariantCulture, $"https://gitlab.com/group/project/-/merge_requests/{iid}"),
			["state"] = "opened",
			["title"] = "Change",
			["draft"] = false,
			["source_branch"] = source,
			["target_branch"] = target,
			["source_project_id"] = sourceProject,
			["target_project_id"] = 42,
		};

	private static GitLabCreateMergeRequestRequestV1 Request(string? description = null)
		=> new("gitlab", "group/project", "Change", "feature/one", "main", description);

	private static Task<GitLabCreateMergeRequestResultV1> CreateAsync(GitLabStubHost host, GitLabCreateMergeRequestRequestV1 request)
		=> host.Steps.CreateMergeRequestV1Async(request, GitLabStubHost.Context("GitLab/CreateMergeRequest"), GitLabStubHost.Cancel);

	private static Task<GitLabGetMergeRequestResultV1> ReadAsync(GitLabStubHost host, long iid)
		=> host.Steps.GetMergeRequestV1Async(
			new("gitlab", "group/project", iid), GitLabStubHost.Context("GitLab/GetMergeRequest"), GitLabStubHost.Cancel);
}
