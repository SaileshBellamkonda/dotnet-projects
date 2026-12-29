// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers <c>GitLab/GetFile</c> over <c>/repository/files/{path}</c>, whose path is one escaped segment and whose <c>ref</c> is required, and
/// <c>CommitFile</c> over <c>/repository/commits</c>, which takes a <c>create</c> or an <c>update</c> action with <c>last_commit_id</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabFileStepTests
{
	private const string REPOSITORY = "https://gitlab.com/api/v4/projects/group%2Fproject/repository/";

	private const string COMMITTED = """{"id":"c1","short_id":"c1","title":"Update a"}""";

	[Fact]
	public async Task AFile_IsReadAsTextFromTheDefaultBranch()
	{
		using GitLabStubHost host = new(new StubReply(File(Encoding.UTF8.GetBytes("héllo\nworld"))));

		GitLabGetFileResultV1 result = await ReadAsync(host, "docs/a.txt").ConfigureAwait(true);

		Assert.Equal(("docs/a.txt", "l1", "héllo\nworld"), (result.Path, result.LastCommitId, result.Content));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(REPOSITORY + "files/docs%2Fa.txt?ref=HEAD", sent.Address.AbsoluteUri);
	}

	// The byte order mark stays, so that writing the text back gives the same bytes.
	[Fact]
	public async Task AByteOrderMark_IsKept()
	{
		using GitLabStubHost host = new(new StubReply(File([0xEF, 0xBB, 0xBF, (byte)'a'])));

		Assert.Equal("\uFEFFa", (await ReadAsync(host, "a.txt").ConfigureAwait(true)).Content);
	}

	[Fact]
	public async Task ThePathAndTheRef_AreEscaped()
	{
		using GitLabStubHost host = new(new StubReply(File([])));

		await ReadAsync(host, "my docs/a#b?.txt", "feature/one&x=1").ConfigureAwait(true);

		Assert.Equal(
			REPOSITORY + "files/my%20docs%2Fa%23b%3F.txt?ref=feature%2Fone%26x%3D1", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("/a.txt")]
	[InlineData("a//b")]
	[InlineData("a/")]
	[InlineData("..")]
	[InlineData("docs/../a")]
	[InlineData("docs/./a")]
	[InlineData("%2e%2e/a")]
	public async Task APathThatIsNotOfAFileBelowTheRoot_FailsWithoutARequest(string path)
	{
		using GitLabStubHost host = new(new StubReply(File([])));

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, path)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => CommitAsync(host, new("gitlab", "group/project", path, "x", "m", "main")))
			.ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("""{"file_path":"a","last_commit_id":"l1","size":5000000,"encoding":"base64","content":""}""", "larger than")]
	[InlineData("""{"file_path":"a","last_commit_id":"l1","encoding":"base64","content":"not base64!"}""", "without its result")]
	[InlineData("""{"file_path":"a","last_commit_id":"l1","encoding":"text","content":"x"}""", "without its result")]
	[InlineData("""{"file_path":"a","encoding":"base64","content":""}""", "without its result")]
	public async Task AnAnswerThatGivesNoText_Fails(string body, string said)
	{
		using GitLabStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, "a")).ConfigureAwait(true);

		Assert.Contains(said, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ABinaryFile_Fails()
	{
		using GitLabStubHost host = new(new StubReply(File([0x89, 0x50, 0x4E, 0x47, 0xFF, 0xFE])));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, "a.png")).ConfigureAwait(true);

		Assert.Contains("is not UTF-8 text", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(1024 * 1024, true)]
	[InlineData((1024 * 1024) + 1, false)]
	public async Task TheSizeOfAFile_IsBounded(int size, bool read)
	{
		JsonObject file = JsonNode.Parse(File(Encoding.ASCII.GetBytes(new string('a', size))))!.AsObject();
		file.Remove("size");
		using GitLabStubHost host = new(new StubReply(file.ToJsonString()));

		if (read)
		{
			Assert.Equal(size, (await ReadAsync(host, "a").ConfigureAwait(true)).Content.Length);
			return;
		}

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, "a")).ConfigureAwait(true);
		Assert.Contains("larger than", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "create", "")]
	[InlineData("l1", "update", ",\"last_commit_id\":\"l1\"")]
	public async Task AFile_IsCommittedAsANewOneOrOverItsLastCommit(string? lastCommitId, string action, string member)
	{
		using GitLabStubHost host = new(new StubReply(COMMITTED, HttpStatusCode.Created));

		GitLabCommitFileResultV1 result = await CommitAsync(
			host, new("gitlab", "group/project", "docs/a.txt", "héllo", "Update a", "feature/one", lastCommitId)).ConfigureAwait(true);

		Assert.Equal(("docs/a.txt", "c1"), (result.Path, result.CommitId));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(REPOSITORY + "commits", sent.Address.AbsoluteUri);
		Assert.Equal(
			$$"""{"branch":"feature/one","commit_message":"Update a","actions":[{"action":"{{action}}","file_path":"docs/a.txt","content":"{{Convert.ToBase64String("héllo"u8)}}","encoding":"base64"{{member}}}]}""",
			sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Theory]
	[InlineData((1024 * 1024) + 1, 'a', "Add", "main")]
	[InlineData((512 * 1024) + 1, 'é', "Add", "main")]
	[InlineData(1, '\uD800', "Add", "main")]
	[InlineData(1, 'a', " ", "main")]
	[InlineData(1, 'a', "Add", "")]
	public async Task ContentThatCannotBeCommitted_FailsWithoutARequest(int length, char character, string message, string branch)
	{
		using GitLabStubHost host = new(new StubReply(COMMITTED));

		await Assert.ThrowsAsync<StepFailureException>(() => CommitAsync(
			host, new("gitlab", "group/project", "a", new string(character, length), message, branch))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A file that changed since it was read has another last commit, which GitLab refuses.
	[Fact]
	public async Task AStaleLastCommit_IsSentOnceAndFails()
	{
		using GitLabStepsServer server = new(
			GitLabStepsServer.Reply("400 Bad Request", """{"message":"You are attempting to update a file that has changed."}"""),
			GitLabStepsServer.Reply("201 Created", COMMITTED));
		using GitLabConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Services.GetRequiredService<IGitLabSteps>()
			.CommitFileV1Async(
				new("gitlab", "42", "a", "x", "m", "main", "l1"), GitLabStubHost.Context("GitLab/CommitFile"), GitLabConnectionHost.Cancel))
			.ConfigureAwait(true);

		Assert.Contains("has changed", failure.Message, StringComparison.Ordinal);
		Assert.Single(server.Requests);
	}

	// Content of a result is text of the service; the bytes that are written are those of the input.
	[Fact]
	public async Task ASecretInAFile_IsRedactedInTheResultAndKeptInWhatIsWritten()
	{
		const string TOKEN = GitLabConnectionHost.TOKEN;
		using GitLabStepsServer server = new(
			GitLabStepsServer.Reply("200 OK", File(Encoding.UTF8.GetBytes($"token={TOKEN}"))), GitLabStepsServer.Reply("201 Created", COMMITTED));
		using GitLabConnectionHost host = new(server.Address);
		IGitLabSteps steps = host.Services.GetRequiredService<IGitLabSteps>();

		GitLabGetFileResultV1 read = await steps.GetFileV1Async(
			new("gitlab", "42", "a"), GitLabStubHost.Context("GitLab/GetFile"), GitLabConnectionHost.Cancel).ConfigureAwait(true);
		await steps.CommitFileV1Async(
			new("gitlab", "42", "a", TOKEN, "m", "main"), GitLabStubHost.Context("GitLab/CommitFile"), GitLabConnectionHost.Cancel)
			.ConfigureAwait(true);

		Assert.Equal("token=[redacted]", read.Content);
		Assert.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(TOKEN)), server.Messages.Last(), StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs, static entry => entry.Contains(TOKEN, StringComparison.Ordinal));
	}

	private static string File(byte[] content)
		=> new JsonObject
		{
			["file_path"] = "docs/a.txt",
			["size"] = content.Length,
			["encoding"] = "base64",
			["content"] = Convert.ToBase64String(content),
			["blob_id"] = "b1",
			["commit_id"] = "h1",
			["last_commit_id"] = "l1",
		}.ToJsonString();

	private static Task<GitLabGetFileResultV1> ReadAsync(GitLabStubHost host, string path, string? reference = null)
		=> host.Steps.GetFileV1Async(
			new("gitlab", "group/project", path, reference), GitLabStubHost.Context("GitLab/GetFile"), GitLabStubHost.Cancel);

	private static Task<GitLabCommitFileResultV1> CommitAsync(GitLabStubHost host, GitLabCommitFileRequestV1 request)
		=> host.Steps.CommitFileV1Async(request, GitLabStubHost.Context("GitLab/CommitFile"), GitLabStubHost.Cancel);
}
