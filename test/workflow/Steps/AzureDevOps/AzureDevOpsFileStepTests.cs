// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers <c>AzureDevOps/GetFile</c> and <c>PushFile</c> over the items, refs and pushes of a repository. An item names the commit it was read at.
/// A push names the commit its branch is at, so that it fails when the branch has moved, and says whether it adds or edits the file.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsFileStepTests
{
	private const string REPOSITORY = "https://dev.azure.com/fabrikam/web/_apis/git/repositories/app/";

	private const string TIP = "23d0bc5b128a10056dc68afece360d8a0fabb014";

	private const string NEXT = "ffe9cba521f00d7f60e322845072238635edb451";

	private const string FILE = REPOSITORY + "items?path=%2Fsrc%2Fa%20b.txt&includeContent=true&includeContentMetadata=true";

	private const string AT_TIP = REPOSITORY + "items?path=%2Fsrc%2Fa%20b.txt&versionDescriptor.version=" + TIP
		+ "&versionDescriptor.versionType=commit&api-version=7.1";

	private static StubReply Refs => new(AzureDevOpsItems.List(
		AzureDevOpsItems.Ref("refs/heads/main-2", NEXT), AzureDevOpsItems.Ref("refs/heads/main", TIP)));

	private static StubReply Existing => new(AzureDevOpsItems.File("/src/a b.txt", TIP).ToJsonString());

	private static StubReply Missing => new("""{"message":"TF401174: The item could not be found."}""", HttpStatusCode.NotFound);

	private static StubReply Pushed
		=> new($$"""{"pushId":1,"commits":[{"commitId":"{{NEXT}}"}],"refUpdates":[{"newObjectId":"{{NEXT}}"}]}""", HttpStatusCode.Created);

	[Fact]
	public async Task AFileOfTheDefaultBranch_IsRead()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.File("/src/a b.txt", TIP, "héllo\n").ToJsonString()));

		AzureDevOpsGetFileResultV1 result = await GetAsync(host, "src/a b.txt").ConfigureAwait(true);

		Assert.Equal(("/src/a b.txt", TIP, "héllo\n"), (result.Path, result.CommitId, result.Content));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(FILE + "&api-version=7.1", sent.Address.AbsoluteUri);
	}

	[Theory]
	[InlineData("feature/x")]
	[InlineData("refs/heads/feature/x")]
	public async Task AFileOfABranch_IsReadByItsName(string branch)
	{
		using AzureDevOpsStubHost host = new(Existing);

		await GetAsync(host, "/src/a b.txt", branch).ConfigureAwait(true);

		Assert.Equal(
			FILE + "&versionDescriptor.version=feature%2Fx&versionDescriptor.versionType=branch&api-version=7.1",
			Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Theory]
	[InlineData("isFolder", "a folder")]
	[InlineData("isBinary", "not text")]
	[InlineData("tooLarge", "larger than")]
	[InlineData("noContent", "without its result")]
	public async Task WhatIsNoTextFile_IsRefused(string kind, string said)
	{
		JsonObject item = AzureDevOpsItems.File("/src", TIP);
		switch (kind)
		{
			case "isFolder":
				item["isFolder"] = true;
				break;
			case "isBinary":
				item["contentMetadata"] = new JsonObject { ["isBinary"] = true };
				break;
			case "tooLarge":
				item["content"] = new string('é', (512 * 1024) + 1);
				break;
			default:
				_ = item.Remove("content");
				break;
		}

		using AzureDevOpsStubHost host = new(new StubReply(item.ToJsonString()));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, "src")).ConfigureAwait(true);

		Assert.Contains(said, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("/")]
	[InlineData("..")]
	[InlineData("src/../a")]
	[InlineData("src//a")]
	[InlineData("src/")]
	public async Task APathThatNamesNoFile_FailsWithoutARequest(string path)
	{
		using AzureDevOpsStubHost host = new(Existing);

		await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, path)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => PushAsync(host, path)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// The branch is found by its whole name, among those that start with it.
	[Fact]
	public async Task APushOfANewFile_AsksForTheTipAndAdds()
	{
		using AzureDevOpsStubHost host = new(Refs, Missing, Pushed);

		AzureDevOpsPushFileResultV1 result = await PushAsync(host, "src/a b.txt", "hé").ConfigureAwait(true);

		Assert.Equal(("/src/a b.txt", NEXT), (result.Path, result.CommitId));
		Assert.Equal(REPOSITORY + "refs?filter=heads%2Fmain&api-version=7.1", host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(AT_TIP, host.Sent[1].Address.AbsoluteUri);
		SentRequest push = host.Sent[2];
		Assert.Equal(HttpMethod.Post, push.Method);
		Assert.Equal(REPOSITORY + "pushes?api-version=7.1", push.Address.AbsoluteUri);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, push.RetryMode);
		Assert.Equal(
			"""{"refUpdates":[{"name":"refs/heads/main","oldObjectId":"23d0bc5b128a10056dc68afece360d8a0fabb014"}],"commits":[{"comment":"Fixes #12 [skip ci]","changes":[{"changeType":"add","item":{"path":"/src/a b.txt"},"newContent":{"content":"aMOp","contentType":"base64encoded"}}]}]}""",
			push.Body);
	}

	[Fact]
	public async Task APushWithACommit_EditsTheFileThere()
	{
		using AzureDevOpsStubHost host = new(Existing, Pushed);

		await PushAsync(host, "/src/a b.txt", oldObjectId: TIP).ConfigureAwait(true);

		Assert.Equal(AT_TIP, host.Sent[0].Address.AbsoluteUri);
		JsonNode body = JsonNode.Parse(host.Sent[1].Body!)!;
		Assert.Equal(TIP, (string?)body["refUpdates"]![0]!["oldObjectId"]);
		Assert.Equal("edit", (string?)body["commits"]![0]!["changes"]![0]!["changeType"]);
		Assert.Equal(2, host.Sent.Count);
	}

	[Fact]
	public async Task ATipOnALaterPage_IsFound()
	{
		using AzureDevOpsStubHost host = new(
			new StubReply(AzureDevOpsItems.List(AzureDevOpsItems.Ref("refs/heads/main-2", NEXT)), Headers: ("x-ms-continuationtoken", "2")),
			new StubReply(AzureDevOpsItems.List(AzureDevOpsItems.Ref("refs/heads/main", TIP))),
			Existing,
			Pushed);

		await PushAsync(host, "src/a b.txt").ConfigureAwait(true);

		Assert.Equal(REPOSITORY + "refs?filter=heads%2Fmain&api-version=7.1&continuationToken=2", host.Sent[1].Address.AbsoluteUri);
		Assert.Equal(AT_TIP, host.Sent[2].Address.AbsoluteUri);
	}

	[Fact]
	public async Task ABranchThatIsNotThere_FailsBeforeThePush()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.List(AzureDevOpsItems.Ref("refs/heads/main-2", NEXT))), Pushed);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => PushAsync(host, "a.txt")).ConfigureAwait(true);

		Assert.Contains("no branch", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task APushOntoAFolder_FailsBeforeThePush()
	{
		JsonObject folder = AzureDevOpsItems.File("/src", TIP);
		folder["isFolder"] = true;
		using AzureDevOpsStubHost host = new(Refs, new StubReply(folder.ToJsonString()), Pushed);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => PushAsync(host, "src")).ConfigureAwait(true);

		Assert.Contains("a folder", failure.Message, StringComparison.Ordinal);
		Assert.Equal(2, host.Sent.Count);
	}

	// Another refusal than one for a missing file is a failure, and a refused push is not sent again.
	[Theory]
	[InlineData(HttpStatusCode.Forbidden, 1)]
	[InlineData(HttpStatusCode.Conflict, 2)]
	public async Task ARefusal_FailsThePush(HttpStatusCode status, int sent)
	{
		StubReply refused = new("""{"message":"TF401028: The reference has already been updated."}""", status);
		using AzureDevOpsStubHost host = sent == 1 ? new(refused, Pushed) : new(Existing, refused, Pushed);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => PushAsync(host, "a.txt", oldObjectId: TIP)).ConfigureAwait(true);

		Assert.Contains("TF401028", failure.Message, StringComparison.Ordinal);
		Assert.Equal(sent, host.Sent.Count);
	}

	[Theory]
	[InlineData(" ", "main", "text")]
	[InlineData("message", " ", "text")]
	[InlineData("message", "main", "noText")]
	[InlineData("message", "main", "tooLarge")]
	public async Task AnUnusablePush_FailsWithoutARequest(string message, string branch, string content)
	{
		using AzureDevOpsStubHost host = new(Refs, Missing, Pushed);

		// Built here: the runner does not carry half a surrogate pair in the data of a test
		string written = content switch
		{
			"noText" => new string((char)0xD800, 1),
			"tooLarge" => new string('é', (512 * 1024) + 1),
			_ => content,
		};

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.PushFileV1Async(
			new("azuredevops", "web", "app", "a.txt", written, message, branch), AzureDevOpsStubHost.Context("AzureDevOps/PushFile"),
			AzureDevOpsStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static Task<AzureDevOpsGetFileResultV1> GetAsync(AzureDevOpsStubHost host, string path, string? branch = null)
		=> host.Steps.GetFileV1Async(
			new("azuredevops", "web", "app", path, branch), AzureDevOpsStubHost.Context("AzureDevOps/GetFile"), AzureDevOpsStubHost.Cancel);

	private static Task<AzureDevOpsPushFileResultV1> PushAsync(
		AzureDevOpsStubHost host, string path, string content = "x", string? oldObjectId = null)
		=> host.Steps.PushFileV1Async(
			new("azuredevops", "web", "app", path, content, "Fixes #12 [skip ci]", "main", oldObjectId),
			AzureDevOpsStubHost.Context("AzureDevOps/PushFile"), AzureDevOpsStubHost.Cancel);
}
