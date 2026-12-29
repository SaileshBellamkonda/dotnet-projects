// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers <c>AzureDevOps/CreateWorkItem</c>, <c>GetWorkItem</c> and <c>UpdateWorkItem</c>. A work item is created and changed with a JSON patch
/// document, and a WIQL query at the project finds one again by the tag that names its key. The description is a field that holds HTML, so the
/// text of a request is encoded; the title, the state and the tags are plain text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsWorkItemStepTests
{
	private const string PROJECT = "web";

	private const string SERVICE = "https://dev.azure.com/fabrikam/";

	private const string ITEMS = SERVICE + "web/_apis/wit/workitems";

	private const string CREATE = ITEMS + "/$Task?$expand=links&api-version=7.1";

	private const string ITEM = ITEMS + "/7?$expand=links&api-version=7.1";

	private const string PATCH_TYPE = "application/json-patch+json";

	private static StubReply Created => new(AzureDevOpsItems.WorkItem(7).ToJsonString());

	[Fact]
	public async Task ACreateWithoutAKey_OnlyCreates()
	{
		using AzureDevOpsStubHost host = new(Created);

		AzureDevOpsCreateWorkItemResultV1 result = await CreateAsync(
			host, new("azuredevops", PROJECT, "Task", "Found a bug", "It broke", ["ops", "urgent"])).ConfigureAwait(true);

		Assert.Equal((7, AzureDevOpsItems.Url(7), "New", false), (result.WorkItemId, result.Url, result.State, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(CREATE, sent.Address.AbsoluteUri);
		Assert.Equal(PATCH_TYPE, sent.ContentType);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal(
			[("add", "/fields/System.Title", "Found a bug"), ("add", "/fields/System.Description", "It broke"), ("add", "/fields/System.Tags", "ops; urgent")],
			Operations(sent));
		Assert.Equal("AzureDevOps/CreateWorkItem", Assert.Single(host.ClientSteps));
	}

	// The description is shown as HTML: markup and the form of a mention in the text stay text. The title is a plain field.
	[Fact]
	public async Task TheDescription_IsEncodedAndKeepsItsLines()
	{
		using AzureDevOpsStubHost host = new(Created);

		await CreateAsync(host, new("azuredevops", PROJECT, "Task", "a <b> & c", "<a href=\"x\">@<d291b0c4></a> & 'so'\r\nnext\nlast"))
			.ConfigureAwait(true);

		(string Op, string Path, string Value)[] operations = Operations(Assert.Single(host.Sent));
		Assert.Equal("a <b> & c", operations[0].Value);
		Assert.Equal(
			"&lt;a href=&quot;x&quot;&gt;@&lt;d291b0c4&gt;&lt;/a&gt; &amp; &#39;so&#39;<br>next<br>last", operations[1].Value);
	}

	[Fact]
	public async Task TheProjectAndTheType_AreEscapedInThePath()
	{
		using AzureDevOpsStubHost host = new(Created);

		await CreateAsync(host, new("azuredevops", "Fabrikam Fiber?", "User Story", "Title")).ConfigureAwait(true);

		Assert.Equal(
			SERVICE + "Fabrikam%20Fiber%3F/_apis/wit/workitems/$User%20Story?$expand=links&api-version=7.1",
			Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	// The connection is asked who it is, the query narrows to its items in the project of the address, and the new item gets the tag.
	[Fact]
	public async Task ACreateWithAKey_LooksFirstAndTagsTheItem()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(AzureDevOpsItems.Found()), Created);

		AzureDevOpsCreateWorkItemResultV1 result = await CreateAsync(host, Keyed(["ops"])).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(SERVICE + "_apis/connectionData?api-version=7.1-preview", host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(SERVICE + "web/_apis/wit/wiql?$top=20&api-version=7.1", host.Sent[1].Address.AbsoluteUri);
		Assert.Equal(HttpMethod.Post, host.Sent[1].Method);
		Assert.Equal(
			"SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = @project AND [System.CreatedBy] = @Me "
				+ $"AND [System.Tags] CONTAINS '{AzureDevOpsItems.Mark()}' ORDER BY [System.CreatedDate] ASC",
			(string?)JsonNode.Parse(host.Sent[1].Body!)!["query"]);
		Assert.Equal($"ops; {AzureDevOpsItems.Mark()}", Operations(host.Sent[2])[^1].Value);
	}

	[Fact]
	public async Task ARepeatedRun_FindsTheItemOfTheFirst()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(AzureDevOpsItems.Found()), Created);
		await CreateAsync(host, Keyed()).ConfigureAwait(true);
		host.Replies.Add(new StubReply(AzureDevOpsItems.CONNECTION_DATA));
		host.Replies.Add(new StubReply(AzureDevOpsItems.Found(7)));
		host.Replies.Add(new StubReply(AzureDevOpsItems.WorkItems(AzureDevOpsItems.WorkItem(7, "ops; " + AzureDevOpsItems.Mark()))));

		AzureDevOpsCreateWorkItemResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.Equal((7, AzureDevOpsItems.Url(7), "New", true), (result.WorkItemId, result.Url, result.State, result.AlreadyExisted));

		// Each run asks the connection who it is, and the second run creates nothing
		Assert.Equal(6, host.Sent.Count);
		Assert.Single(host.Sent, static sent => sent.ContentType == PATCH_TYPE);
		Assert.Equal(2, host.Sent.Count(static sent => sent.Address.AbsolutePath == "/fabrikam/_apis/connectionData"));
		Assert.Equal(ITEMS + "?ids=7&$expand=links&api-version=7.1", host.Sent[5].Address.AbsoluteUri);
	}

	// Another user can put the tag on an item of their own, and a tag of another key names another item.
	[Fact]
	public async Task ATagOfAnotherUserOrKey_DoesNotCount()
	{
		string items = AzureDevOpsItems.WorkItems(
			AzureDevOpsItems.WorkItem(1, AzureDevOpsItems.Mark(), AzureDevOpsItems.OTHER),
			AzureDevOpsItems.WorkItem(2, AzureDevOpsItems.Mark("another-key")),
			AzureDevOpsItems.WorkItem(3));
		using AzureDevOpsStubHost host = new(
			new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(AzureDevOpsItems.Found(1, 2, 3)), new StubReply(items), Created);

		AzureDevOpsCreateWorkItemResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(7, result.WorkItemId);
	}

	// Tags of workflow input cannot claim a key: one that looks like a marker is left out, also with spaces or capitals.
	[Fact]
	public async Task AMarkerAmongTheTags_IsLeftOut()
	{
		using AzureDevOpsStubHost host = new(Created);

		await CreateAsync(
			host, new("azuredevops", PROJECT, "Task", "Title", Tags: ["ops", "  GB-IDEM-" + AzureDevOpsItems.Mark("another-key")[8..]]))
			.ConfigureAwait(true);

		Assert.Equal("ops", Operations(Assert.Single(host.Sent))[^1].Value);
	}

	[Fact]
	public async Task AConnectionThatCannotSayWhoItIs_FailsBeforeAnythingIsCreated()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsReplies.FORBIDDEN, HttpStatusCode.Forbidden), Created);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Keyed())).ConfigureAwait(true);

		Assert.Contains("who it is", failure.Message, StringComparison.Ordinal);
		Assert.Contains("403", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData("", "Task", "Title", null, "ops")]
	[InlineData("..", "Task", "Title", null, "ops")]
	[InlineData(PROJECT, "a/b", "Title", null, "ops")]
	[InlineData(PROJECT, "Task", " ", null, "ops")]
	[InlineData(PROJECT, "Task", "Title", " ", "ops")]
	[InlineData(PROJECT, "Task", "Title", null, "a;b")]
	[InlineData(PROJECT, "Task", "Title", null, "a,b")]
	[InlineData(PROJECT, "Task", "Title", null, " ")]
	public async Task AnUnusableCreate_FailsWithoutARequest(string project, string type, string title, string? key, string tag)
	{
		using AzureDevOpsStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, new("azuredevops", project, type, title, Tags: [tag], IdempotencyKey: key))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// The description comes back as Azure DevOps stores it, which for this field is HTML.
	[Fact]
	public async Task AGet_ReadsTheItem()
	{
		JsonObject item = AzureDevOpsItems.WorkItem(7, "ops; urgent", description: "<div>It &amp; broke</div>", rev: 4);
		using AzureDevOpsStubHost host = new(new StubReply(item.ToJsonString()));

		AzureDevOpsGetWorkItemResultV1 result = await GetAsync(host, 7).ConfigureAwait(true);

		Assert.Equal(
			(7, AzureDevOpsItems.Url(7), "New", 4, "Task", "Found a bug", "<div>It &amp; broke</div>"),
			(result.WorkItemId, result.Url, result.State, result.Rev, result.Type, result.Title, result.Description));
		Assert.Equal(["ops", "urgent"], result.Tags);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(ITEM, sent.Address.AbsoluteUri);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task AGetOfNoId_FailsWithoutARequest(long id)
	{
		using AzureDevOpsStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, id)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("""{"id":7,"rev":1}""")]
	[InlineData("""{"id":7,"rev":1,"fields":{"System.State":"New"}}""")]
	[InlineData("""{"id":0}""")]
	public async Task AnAnswerWithoutTheItem_Fails(string body)
	{
		using AzureDevOpsStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, 7)).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	// The test on /rev comes first, so that nothing is changed when the item has moved on.
	[Fact]
	public async Task AnUpdate_TestsTheRevisionItIsFor()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.WorkItem(7, rev: 5).ToJsonString()));

		AzureDevOpsUpdateWorkItemResultV1 result = await UpdateAsync(host, new("azuredevops", PROJECT, 7, "New title", "Active", ExpectedRev: 4))
			.ConfigureAwait(true);

		Assert.Equal((7, AzureDevOpsItems.Url(7), "New", 5), (result.WorkItemId, result.Url, result.State, result.Rev));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Patch, sent.Method);
		Assert.Equal(ITEM, sent.Address.AbsoluteUri);
		Assert.Equal(PATCH_TYPE, sent.ContentType);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal(
			[("test", "/rev", "4"), ("add", "/fields/System.Title", "New title"), ("add", "/fields/System.State", "Active")],
			Operations(sent));
		Assert.Contains("\"value\":4}", sent.Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AStaleRevision_FailsAndIsSentOnce()
	{
		using AzureDevOpsStubHost host = new(
			new StubReply("""{"message":"The test operation on /rev failed."}""", HttpStatusCode.PreconditionFailed), Created);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => UpdateAsync(host, new("azuredevops", PROJECT, 7, "New title", ExpectedRev: 3))).ConfigureAwait(true);

		Assert.Contains("412", failure.Message, StringComparison.Ordinal);
		Assert.Contains("/rev failed", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	// Without the tags that name keys, a later run of a create would not find its item. They are read and kept.
	[Theory]
	[InlineData(new[] { "new" }, "old; ", "new; ")]
	[InlineData(new string[0], "old; ", "")]
	public async Task AnUpdateOfTheTags_KeepsTheOnesThatNameKeys(string[] tags, string before, string after)
	{
		string item = AzureDevOpsItems.WorkItem(7, before + AzureDevOpsItems.Mark()).ToJsonString();
		using AzureDevOpsStubHost host = new(new StubReply(item), new StubReply(item));

		await UpdateAsync(host, new("azuredevops", PROJECT, 7, Tags: tags)).ConfigureAwait(true);

		Assert.Equal(HttpMethod.Get, host.Sent[0].Method);
		Assert.Equal(("replace", "/fields/System.Tags", after + AzureDevOpsItems.Mark()), Assert.Single(Operations(host.Sent[1])));
	}

	// An add would join the tags to those of the item; a replace with no text removes them.
	[Fact]
	public async Task AnEmptyListOfTags_RemovesThemAll()
	{
		string item = AzureDevOpsItems.WorkItem(7, "old").ToJsonString();
		using AzureDevOpsStubHost host = new(new StubReply(item), new StubReply(item));

		await UpdateAsync(host, new("azuredevops", PROJECT, 7, Tags: [])).ConfigureAwait(true);

		Assert.Equal(("replace", "/fields/System.Tags", string.Empty), Assert.Single(Operations(host.Sent[1])));
	}

	[Theory]
	[InlineData(7, null, null, null)]
	[InlineData(0, "Title", null, null)]
	[InlineData(7, " ", null, null)]
	[InlineData(7, null, "", null)]
	[InlineData(7, "Title", null, 0L)]
	public async Task AnUnusableUpdate_FailsWithoutARequest(long id, string? title, string? state, long? expectedRev)
	{
		using AzureDevOpsStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(
			() => UpdateAsync(host, new("azuredevops", PROJECT, id, title, state, ExpectedRev: expectedRev))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static AzureDevOpsCreateWorkItemRequestV1 Keyed(IReadOnlyList<string>? tags = null)
		=> new("azuredevops", PROJECT, "Task", "Found a bug", Tags: tags, IdempotencyKey: AzureDevOpsItems.KEY);

	private static (string Op, string Path, string Value)[] Operations(SentRequest sent)
		=> [.. JsonNode.Parse(sent.Body!)!.AsArray().Select(static operation =>
			((string)operation!["op"]!, (string)operation["path"]!, operation["value"]!.ToString()))];

	private static Task<AzureDevOpsCreateWorkItemResultV1> CreateAsync(AzureDevOpsStubHost host, AzureDevOpsCreateWorkItemRequestV1 request)
		=> host.Steps.CreateWorkItemV1Async(request, AzureDevOpsStubHost.Context("AzureDevOps/CreateWorkItem"), AzureDevOpsStubHost.Cancel);

	private static Task<AzureDevOpsGetWorkItemResultV1> GetAsync(AzureDevOpsStubHost host, long id)
		=> host.Steps.GetWorkItemV1Async(
			new("azuredevops", PROJECT, id), AzureDevOpsStubHost.Context("AzureDevOps/GetWorkItem"), AzureDevOpsStubHost.Cancel);

	private static Task<AzureDevOpsUpdateWorkItemResultV1> UpdateAsync(AzureDevOpsStubHost host, AzureDevOpsUpdateWorkItemRequestV1 request)
		=> host.Steps.UpdateWorkItemV1Async(request, AzureDevOpsStubHost.Context("AzureDevOps/UpdateWorkItem"), AzureDevOpsStubHost.Cancel);
}
