// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers <c>GitHub/GetFile</c> and <c>PutFile</c> over <c>/repos/{owner}/{repo}/contents/{path}</c>, which carries content as base64, gives
/// <c>encoding</c> <c>none</c> for a file too large for it and lists a directory as an array.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubFileStepTests
{
	private const string CONTENTS = "https://api.github.com/repos/octocat/Hello-World/contents/";

	private const string WRITTEN = """{"content":{"path":"docs/a.txt","sha":"b1"},"commit":{"sha":"c1"}}""";

	[Fact]
	public async Task AFile_IsReadAsText()
	{
		// GitHub breaks the base64 into lines
		using GitHubStubHost host = new(new StubReply(File(Encoding.UTF8.GetBytes("héllo\nworld, this is a longer line of text"), wrap: true)));

		GitHubGetFileResultV1 result = await ReadAsync(host, "docs/a.txt").ConfigureAwait(true);

		Assert.Equal(("docs/a.txt", "a1", "héllo\nworld, this is a longer line of text"), (result.Path, result.Sha, result.Content));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(CONTENTS + "docs/a.txt", sent.Address.AbsoluteUri);
	}

	// The byte order mark stays, so that writing the text back gives the same bytes.
	[Fact]
	public async Task AByteOrderMark_IsKept()
	{
		using GitHubStubHost host = new(new StubReply(File([0xEF, 0xBB, 0xBF, (byte)'a'])));

		GitHubGetFileResultV1 result = await ReadAsync(host, "a.txt").ConfigureAwait(true);

		Assert.Equal("\uFEFFa", result.Content);
	}

	[Fact]
	public async Task ThePathAndTheRef_AreEscapedSegmentBySegment()
	{
		using GitHubStubHost host = new(new StubReply(File([])));

		await ReadAsync(host, "my docs/a#b?.txt", "feature/one&x=1").ConfigureAwait(true);

		Assert.Equal(CONTENTS + "my%20docs/a%23b%3F.txt?ref=feature%2Fone%26x%3D1", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("/a.txt")]
	[InlineData("a//b")]
	[InlineData("a/")]
	[InlineData("..")]
	[InlineData("docs/../../issues")]
	[InlineData("docs/./a")]
	[InlineData("%2e%2e/a")]
	public async Task APathThatIsNotOfAFileBelowTheRoot_FailsWithoutARequest(string path)
	{
		using GitHubStubHost host = new(new StubReply(File([])));

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, path)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => WriteAsync(host, new("github", "octocat", "Hello-World", path, "x", "m")))
			.ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("""[{"type":"file","path":"docs/a.txt"}]""", "names a directory")]
	[InlineData("""{"type":"submodule","sha":"a1","path":"lib"}""", "is not a file")]
	[InlineData("""{"type":"symlink","sha":"a1","path":"link","target":"x"}""", "is not a file")]
	[InlineData("""{"type":"file","sha":"a1","path":"big","encoding":"none","content":"","size":5000000}""", "larger than")]
	[InlineData("""{"type":"file","sha":"a1","path":"a","encoding":"base64","content":"not base64!"}""", "without its result")]
	[InlineData("""{"type":"file","path":"a","encoding":"base64","content":""}""", "without its result")]
	public async Task AnAnswerThatGivesNoText_Fails(string body, string said)
	{
		using GitHubStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, "a")).ConfigureAwait(true);

		Assert.Contains(said, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ABinaryFile_Fails()
	{
		using GitHubStubHost host = new(new StubReply(File([0x89, 0x50, 0x4E, 0x47, 0xFF, 0xFE])));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, "a.png")).ConfigureAwait(true);

		Assert.Contains("is not UTF-8 text", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(1024 * 1024, true)]
	[InlineData((1024 * 1024) + 1, false)]
	public async Task TheSizeOfAFile_IsBounded(int size, bool read)
	{
		byte[] content = Encoding.ASCII.GetBytes(new string('a', size));
		using GitHubStubHost host = new(new StubReply(File(content)), new StubReply(WRITTEN));

		if (read)
		{
			Assert.Equal(size, (await ReadAsync(host, "a").ConfigureAwait(true)).Content.Length);
			return;
		}

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, "a")).ConfigureAwait(true);
		Assert.Contains("larger than", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AFile_IsWrittenWithItsSha()
	{
		using GitHubStubHost host = new(new StubReply(WRITTEN));

		GitHubPutFileResultV1 result = await WriteAsync(
			host, new("github", "octocat", "Hello-World", "docs/a.txt", "héllo", "Update a", "feature/one", "a1")).ConfigureAwait(true);

		Assert.Equal(("docs/a.txt", "b1", "c1"), (result.Path, result.Sha, result.CommitSha));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Put, sent.Method);
		Assert.Equal(CONTENTS + "docs/a.txt", sent.Address.AbsoluteUri);
		Assert.Equal($$"""{"message":"Update a","content":"{{Convert.ToBase64String("héllo"u8)}}","branch":"feature/one","sha":"a1"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Fact]
	public async Task AnEmptyNewFile_IsWrittenWithoutShaAndBranch()
	{
		using GitHubStubHost host = new(new StubReply(WRITTEN, HttpStatusCode.Created));

		await WriteAsync(host, new("github", "octocat", "Hello-World", "docs/a.txt", string.Empty, "Add a")).ConfigureAwait(true);

		Assert.Equal("""{"message":"Add a","content":""}""", Assert.Single(host.Sent).Body);
	}

	[Theory]
	[InlineData((1024 * 1024) + 1, 'a', "Add")]
	[InlineData((512 * 1024) + 1, 'é', "Add")]
	[InlineData(1, '\uD800', "Add")]
	[InlineData(1, 'a', " ")]
	public async Task ContentThatCannotBeWritten_FailsWithoutARequest(int length, char character, string message)
	{
		using GitHubStubHost host = new(new StubReply(WRITTEN));

		await Assert.ThrowsAsync<StepFailureException>(() => WriteAsync(
			host, new("github", "octocat", "Hello-World", "a", new string(character, length), message))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A file that changed since it was read has another sha, which GitHub refuses with 409.
	[Fact]
	public async Task AStaleSha_IsSentOnceAndFails()
	{
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("409 Conflict", """{"message":"docs/a.txt does not match a1"}"""), GitHubStepsServer.Reply("200 OK", WRITTEN));
		using GitHubConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Services.GetRequiredService<IGitHubSteps>()
			.PutFileV1Async(
				new("github", "o", "r", "docs/a.txt", "x", "m", Sha: "a1"), GitHubStubHost.Context("GitHub/PutFile"), GitHubConnectionHost.Cancel))
			.ConfigureAwait(true);

		Assert.Contains("409", failure.Message, StringComparison.Ordinal);
		Assert.Single(server.Requests);
	}

	// Content of a result is text of the service; the bytes that are written are those of the input.
	[Fact]
	public async Task ASecretInAFile_IsRedactedInTheResultAndKeptInWhatIsWritten()
	{
		const string TOKEN = GitHubConnectionHost.TOKEN;
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("200 OK", File(Encoding.UTF8.GetBytes($"token={TOKEN}"))), GitHubStepsServer.Reply("200 OK", WRITTEN));
		using GitHubConnectionHost host = new(server.Address);
		IGitHubSteps steps = host.Services.GetRequiredService<IGitHubSteps>();

		GitHubGetFileResultV1 read = await steps.GetFileV1Async(
			new("github", "o", "r", "a"), GitHubStubHost.Context("GitHub/GetFile"), GitHubConnectionHost.Cancel).ConfigureAwait(true);
		await steps.PutFileV1Async(
			new("github", "o", "r", "a", TOKEN, "m"), GitHubStubHost.Context("GitHub/PutFile"), GitHubConnectionHost.Cancel).ConfigureAwait(true);

		Assert.Equal("token=[redacted]", read.Content);
		Assert.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(TOKEN)), server.Messages.Last(), StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs, static entry => entry.Contains(TOKEN, StringComparison.Ordinal));
	}

	private static string File(byte[] content, bool wrap = false)
	{
		string encoded = Convert.ToBase64String(content, wrap ? Base64FormattingOptions.InsertLineBreaks : Base64FormattingOptions.None);
		return new JsonObject
		{
			["type"] = "file",
			["encoding"] = "base64",
			["size"] = content.Length,
			["path"] = "docs/a.txt",
			["sha"] = "a1",
			["content"] = encoded,
		}.ToJsonString();
	}

	private static Task<GitHubGetFileResultV1> ReadAsync(GitHubStubHost host, string path, string? reference = null)
		=> host.Steps.GetFileV1Async(
			new("github", "octocat", "Hello-World", path, reference), GitHubStubHost.Context("GitHub/GetFile"), GitHubStubHost.Cancel);

	private static Task<GitHubPutFileResultV1> WriteAsync(GitHubStubHost host, GitHubPutFileRequestV1 request)
		=> host.Steps.PutFileV1Async(request, GitHubStubHost.Context("GitHub/PutFile"), GitHubStubHost.Cancel);
}
