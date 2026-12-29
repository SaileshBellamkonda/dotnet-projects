// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers <c>GitLab/AddNote</c> over <c>/projects/{id}/issues/{iid}/notes</c> and <c>merge_requests/{iid}/notes</c>. GitLab writes notes of its
/// own with <c>system</c>, and answers a text that is only quick actions without a note.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabNoteStepTests
{
	private const string PROJECT = "group/project";

	private const string NOTES = "https://gitlab.com/api/v4/projects/group%2Fproject/issues/6/notes";

	private static StubReply Created => new(GitLabItems.Note(302, "Done").ToJsonString(), HttpStatusCode.Created);

	[Theory]
	[InlineData(GitLabNoteTarget.Issue, "issues")]
	[InlineData(GitLabNoteTarget.MergeRequest, "merge_requests")]
	public async Task ANote_IsAddedToAnIssueOrAMergeRequest(GitLabNoteTarget target, string segment)
	{
		using GitLabStubHost host = new(Created);

		GitLabAddNoteResultV1 result = await AddAsync(host, new("gitlab", PROJECT, target, 6, "Done")).ConfigureAwait(true);

		Assert.Equal((302, false), (result.Id, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal($"https://gitlab.com/api/v4/projects/group%2Fproject/{segment}/6/notes", sent.Address.AbsoluteUri);
		Assert.Equal("""{"body":"Done"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal("GitLab/AddNote", Assert.Single(host.ClientSteps));
	}

	[Fact]
	public async Task AKeyedNote_LooksFirstAmongTheNewestAndMarksTheText()
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Me), new StubReply("[]"), Created);

		await AddAsync(host, Keyed()).ConfigureAwait(true);

		Assert.Equal("https://gitlab.com/api/v4/user", host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(NOTES + "?sort=desc&order_by=created_at&per_page=100", host.Sent[1].Address.AbsoluteUri);
		Assert.Equal("Done\n\n" + GitLabItems.Mark(), Body(host.Sent[2]));
	}

	[Fact]
	public async Task ARepeatedRun_FindsTheNoteOfTheFirst()
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Me), new StubReply("[]"), Created);
		await AddAsync(host, Keyed()).ConfigureAwait(true);
		host.Replies.Add(new StubReply(GitLabItems.Me));
		host.Replies.Add(new StubReply(GitLabItems.List(GitLabItems.Note(302, Body(host.Sent[2])!))));

		GitLabAddNoteResultV1 result = await AddAsync(host, Keyed()).ConfigureAwait(true);

		Assert.Equal((302, true), (result.Id, result.AlreadyExisted));
		Assert.Single(host.Sent, static sent => sent.Method == HttpMethod.Post);
		Assert.Equal(2, host.Sent.Count(static sent => sent.Address.AbsolutePath == "/api/v4/user"));
	}

	[Fact]
	public async Task ANoteOfAnotherUserOfTheServiceOrOfAnotherKey_DoesNotCount()
	{
		string list = GitLabItems.List(
			GitLabItems.Note(1, GitLabItems.Mark(), GitLabItems.OTHER),
			GitLabItems.Note(2, GitLabItems.Mark(), system: true),
			GitLabItems.Note(3, GitLabItems.Mark("another-key")));
		using GitLabStubHost host = new(new StubReply(GitLabItems.Me), new StubReply(list), Created);

		GitLabAddNoteResultV1 result = await AddAsync(host, Keyed()).ConfigureAwait(true);

		Assert.Equal((302, false), (result.Id, result.AlreadyExisted));
	}

	[Fact]
	public async Task ANoteOnALaterPage_IsFound()
	{
		using GitLabStubHost host = new(
			new StubReply(GitLabItems.Me),
			new StubReply(GitLabItems.List(GitLabItems.Note(2, "Me too")), Headers: ("Link", $"""<{NOTES}?page=2>; rel="next" """)),
			new StubReply(GitLabItems.List(GitLabItems.Note(1, GitLabItems.Mark()))));

		GitLabAddNoteResultV1 result = await AddAsync(host, Keyed()).ConfigureAwait(true);

		Assert.Equal((1, true), (result.Id, result.AlreadyExisted));
	}

	[Fact]
	public async Task AMarkerInTheInput_IsBroken()
	{
		using GitLabStubHost host = new(Created);

		await AddAsync(host, new("gitlab", PROJECT, GitLabNoteTarget.Issue, 6, "x " + GitLabItems.Mark())).ConfigureAwait(true);

		Assert.DoesNotContain("gb-idem-", Body(Assert.Single(host.Sent))!, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(GitLabNoteTarget.Issue, 6, " ", null)]
	[InlineData(GitLabNoteTarget.Issue, 0, "Done", null)]
	[InlineData((GitLabNoteTarget)7, 6, "Done", null)]
	[InlineData(GitLabNoteTarget.Issue, 6, "Done", " ")]
	public async Task AnUnusableInput_FailsWithoutARequest(GitLabNoteTarget target, long iid, string body, string? key)
	{
		using GitLabStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(() => AddAsync(host, new("gitlab", PROJECT, target, iid, body, key))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A text that is only quick actions makes no note.
	[Fact]
	public async Task AnAnswerWithoutANote_Fails()
	{
		using GitLabStubHost host = new(new StubReply("""{"commands_changes":{},"summary":["Closed this issue."]}""", HttpStatusCode.Accepted));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => AddAsync(host, new("gitlab", PROJECT, GitLabNoteTarget.Issue, 6, "/close"))).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	private static GitLabAddNoteRequestV1 Keyed() => new("gitlab", PROJECT, GitLabNoteTarget.Issue, 6, "Done", GitLabItems.KEY);

	private static string? Body(SentRequest sent) => JsonNode.Parse(sent.Body!)!["body"]?.GetValue<string>();

	private static Task<GitLabAddNoteResultV1> AddAsync(GitLabStubHost host, GitLabAddNoteRequestV1 request)
		=> host.Steps.AddNoteV1Async(request, GitLabStubHost.Context("GitLab/AddNote"), GitLabStubHost.Cancel);
}
