// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// GitLab runs a line that starts with <c>/</c> in the text of an issue or a merge request and in a note as a quick action, with the rights of the
/// token. A step sends such a line with <c>\</c> before the <c>/</c>, which Markdown shows as the <c>/</c> alone, unless the request allows quick
/// actions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabQuickActionTests
{
	[Theory]
	[InlineData("/close", "\\/close")]
	[InlineData("  /close", "  \\/close")]
	[InlineData("\t/merge", "\t\\/merge")]
	[InlineData("\u00A0/approve", "\u00A0\\/approve")]
	[InlineData("\uFEFF/close", "\uFEFF\\/close")]
	[InlineData("Done\n/merge\nThanks", "Done\n\\/merge\nThanks")]
	[InlineData("a\r\n/close\r\n/reopen", "a\r\n\\/close\r\n\\/reopen")]
	[InlineData("a\r/close", "a\r\\/close")]
	[InlineData("a\u2028/close", "a\u2028\\/close")]
	[InlineData("\n\n/close", "\n\n\\/close")]
	[InlineData("//close", "\\//close")]
	[InlineData(">>>\n/close\n>>>", ">>>\n\\/close\n>>>")]
	// Code is not told apart: what GitLab takes for code is not what a reader of the Markdown does
	[InlineData("```\n/usr/bin\n```", "```\n\\/usr/bin\n```")]
	[InlineData("<!--\n```\n-->\n/close\n```", "<!--\n```\n-->\n\\/close\n```")]
	public async Task ALineThatStartsWithASlash_IsSentAsText(string text, string sent)
	{
		Assert.Equal(sent, await IssueAsync(text).ConfigureAwait(true));
		Assert.Equal(sent, await NoteAsync(text).ConfigureAwait(true));
		Assert.Equal(sent, await MergeAsync(text).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("see /usr/bin and 1/2")]
	[InlineData("> /close")]
	[InlineData("\\/close")]
	[InlineData("a / b\nc/")]
	public async Task OtherText_IsSentAsItIs(string text)
	{
		Assert.Equal(text, await IssueAsync(text).ConfigureAwait(true));
		Assert.Equal(text, await NoteAsync(text).ConfigureAwait(true));
		Assert.Equal(text, await MergeAsync(text).ConfigureAwait(true));
	}

	[Fact]
	public async Task ARequestThatAllowsQuickActions_SendsTheTextAsItIs()
	{
		const string TEXT = "Ready\n/assign @octocat";

		Assert.Equal(TEXT, await IssueAsync(TEXT, allow: true).ConfigureAwait(true));
		Assert.Equal(TEXT, await NoteAsync(TEXT, allow: true).ConfigureAwait(true));
		Assert.Equal(TEXT, await MergeAsync(TEXT, allow: true).ConfigureAwait(true));
	}

	// The comment that names the key is put under the text afterwards and is what a later run looks for.
	[Fact]
	public async Task TheMarkerOfAKey_StaysAsItIs()
	{
		using GitLabStubHost host = new(
			new StubReply(GitLabItems.Me), new StubReply("[]"), new StubReply(GitLabItems.Note(1, "x").ToJsonString(), HttpStatusCode.Created));
		GitLabAddNoteRequestV1 request = new("gitlab", "42", GitLabNoteTarget.Issue, 6, "/close", GitLabItems.KEY);

		await AddAsync(host, request).ConfigureAwait(true);
		string sent = Member(host.Sent[2], "body");
		host.Replies.Add(new StubReply(GitLabItems.Me));
		host.Replies.Add(new StubReply(GitLabItems.List(GitLabItems.Note(1, sent))));
		GitLabAddNoteResultV1 repeated = await AddAsync(host, request).ConfigureAwait(true);

		Assert.Equal("\\/close\n\n" + GitLabItems.Mark(), sent);
		Assert.True(repeated.AlreadyExisted);
	}

	private static async Task<string> IssueAsync(string text, bool allow = false)
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Issue(6).ToJsonString(), HttpStatusCode.Created));
		await host.Steps.CreateIssueV1Async(
			new("gitlab", "42", "Title", text, AllowQuickActions: allow), GitLabStubHost.Context("GitLab/CreateIssue"), GitLabStubHost.Cancel)
			.ConfigureAwait(true);
		return Member(Assert.Single(host.Sent), "description");
	}

	private static async Task<string> NoteAsync(string text, bool allow = false)
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Note(1, "x").ToJsonString(), HttpStatusCode.Created));
		await AddAsync(host, new("gitlab", "42", GitLabNoteTarget.MergeRequest, 6, text, AllowQuickActions: allow)).ConfigureAwait(true);
		return Member(Assert.Single(host.Sent), "body");
	}

	private static async Task<string> MergeAsync(string text, bool allow = false)
	{
		JsonObject created = new() { ["iid"] = 1, ["web_url"] = "https://gitlab.com/g/p/-/merge_requests/1", ["state"] = "opened" };
		using GitLabStubHost host = new(new StubReply("[]"), new StubReply(created.ToJsonString(), HttpStatusCode.Created));
		await host.Steps.CreateMergeRequestV1Async(
			new("gitlab", "42", "Title", "one", "main", text, AllowQuickActions: allow),
			GitLabStubHost.Context("GitLab/CreateMergeRequest"), GitLabStubHost.Cancel).ConfigureAwait(true);
		return Member(host.Sent[1], "description");
	}

	private static Task<GitLabAddNoteResultV1> AddAsync(GitLabStubHost host, GitLabAddNoteRequestV1 request)
		=> host.Steps.AddNoteV1Async(request, GitLabStubHost.Context("GitLab/AddNote"), GitLabStubHost.Cancel);

	private static string Member(SentRequest sent, string name) => JsonNode.Parse(sent.Body!)![name]!.GetValue<string>();
}
