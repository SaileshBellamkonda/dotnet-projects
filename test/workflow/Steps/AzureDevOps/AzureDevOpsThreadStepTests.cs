// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers <c>AzureDevOps/AddPullRequestThread</c>. The comment of a thread is Markdown and is sent as it is written; a thread with a key has a
/// hidden comment under its text that names it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsThreadStepTests
{
	private const string THREADS
		= "https://dev.azure.com/fabrikam/web/_apis/git/repositories/app/pullRequests/22/threads?api-version=7.1";

	private static StubReply Added => new(AzureDevOpsItems.Thread(148, "added").ToJsonString());

	private static string Marked => $"Looks <b>good</b> @<d291b0c4>\n\n<!-- {AzureDevOpsItems.Mark()} -->";

	[Fact]
	public async Task AThreadWithoutAKey_IsOnlyAdded()
	{
		using AzureDevOpsStubHost host = new(Added);

		AzureDevOpsAddPullRequestThreadResultV1 result = await AddAsync(host, "Looks <b>good</b> @<d291b0c4>").ConfigureAwait(true);

		Assert.Equal((148, false), (result.ThreadId, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(THREADS, sent.Address.AbsoluteUri);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		JsonNode body = JsonNode.Parse(sent.Body!)!;
		JsonNode comment = Assert.Single(body["comments"]!.AsArray())!;
		Assert.Equal(
			(1, 0, 1, "Looks <b>good</b> @<d291b0c4>"),
			((int)body["status"]!, (int)comment["parentCommentId"]!, (int)comment["commentType"]!, (string)comment["content"]!));
	}

	[Fact]
	public async Task AThreadWithAKey_LooksFirstAndMarksTheText()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(AzureDevOpsItems.List()), Added);

		AzureDevOpsAddPullRequestThreadResultV1 result = await AddAsync(host, "Looks <b>good</b> @<d291b0c4>", AzureDevOpsItems.KEY)
			.ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(HttpMethod.Get, host.Sent[1].Method);
		Assert.Equal(THREADS, host.Sent[1].Address.AbsoluteUri);
		Assert.Equal(Marked, Content(host.Sent[2]));
	}

	[Fact]
	public async Task ARepeatedRun_FindsTheThreadOfTheFirst()
	{
		using AzureDevOpsStubHost host = new(
			new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(AzureDevOpsItems.List(AzureDevOpsItems.Thread(148, Marked))));

		AzureDevOpsAddPullRequestThreadResultV1 result = await AddAsync(host, "Looks good", AzureDevOpsItems.KEY).ConfigureAwait(true);

		Assert.Equal((148, true), (result.ThreadId, result.AlreadyExisted));
		Assert.DoesNotContain(host.Sent, static sent => sent.Method == HttpMethod.Post);
	}

	[Fact]
	public async Task AThreadOfAnotherUserOrKeyOrADeletedOne_DoesNotCount()
	{
		string list = AzureDevOpsItems.List(
			AzureDevOpsItems.Thread(1, Marked, AzureDevOpsItems.OTHER),
			AzureDevOpsItems.Thread(2, $"<!-- {AzureDevOpsItems.Mark("another-key")} -->"),
			AzureDevOpsItems.Thread(3, Marked, isDeleted: true),
			new JsonObject { ["id"] = 4 });
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(list), Added);

		AzureDevOpsAddPullRequestThreadResultV1 result = await AddAsync(host, "Looks good", AzureDevOpsItems.KEY).ConfigureAwait(true);

		Assert.Equal((148, false), (result.ThreadId, result.AlreadyExisted));
	}

	// Text of workflow input cannot claim a key: what looks like a marker in it is broken.
	[Fact]
	public async Task AMarkerInTheInput_IsBroken()
	{
		using AzureDevOpsStubHost host = new(Added);

		await AddAsync(host, $"x <!-- {AzureDevOpsItems.Mark("another-key")} -->").ConfigureAwait(true);

		Assert.DoesNotContain("gb-idem-", Content(Assert.Single(host.Sent)), StringComparison.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData("app", 22, " ", null)]
	[InlineData("app", 0, "Looks good", null)]
	[InlineData("app", 22, "Looks good", " ")]
	[InlineData("", 22, "Looks good", null)]
	public async Task AnUnusableInput_FailsWithoutARequest(string repository, long pullRequestId, string text, string? key)
	{
		using AzureDevOpsStubHost host = new(Added);

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.AddPullRequestThreadV1Async(
			new("azuredevops", "web", repository, pullRequestId, text, key), AzureDevOpsStubHost.Context("AzureDevOps/AddPullRequestThread"),
			AzureDevOpsStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static string Content(SentRequest sent) => (string)JsonNode.Parse(sent.Body!)!["comments"]![0]!["content"]!;

	private static Task<AzureDevOpsAddPullRequestThreadResultV1> AddAsync(AzureDevOpsStubHost host, string text, string? key = null)
		=> host.Steps.AddPullRequestThreadV1Async(
			new("azuredevops", "web", "app", 22, text, key), AzureDevOpsStubHost.Context("AzureDevOps/AddPullRequestThread"),
			AzureDevOpsStubHost.Cancel);
}
