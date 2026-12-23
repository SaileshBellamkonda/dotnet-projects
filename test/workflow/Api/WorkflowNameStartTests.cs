// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that a restricted caller starts only workflows of allowed names and never replaces an instance it may not see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: a name outside the patterns is refused with 403 before any
/// store call; an id held by an instance the caller may not see answers exactly as any taken id answers, and with the
/// option that replaces an existing instance (<c>reuseIfStatus</c>) the hidden instance is left alone, because the
/// replacement would erase its history and give the id to a run of the requested name.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameStartTests
{
	private const string ROUTE = "default/workflows";

	private static string Body(string name, string? instanceId = null, string? reuseIfStatus = null)
		=> $$"""{"name":"{{name}}"{{(instanceId is null ? string.Empty : $",\"instanceId\":\"{instanceId}\"")}}{{(reuseIfStatus is null ? string.Empty : $",\"reuseIfStatus\":\"{reuseIfStatus}\"")}}}""";

	private static WorkflowSnapshot Existing(string name)
		=> RunFixtures.Snapshot(WorkflowStatus.Completed, "order-1") with { Name = name };

	private static Task<HttpResponseMessage> StartAsync(WorkflowNameTestHost host, string json)
		=> host.PostAsync(ROUTE, WorkflowApiPolicies.WORKFLOWS_CREATE, json);

	[Fact]
	public async Task RestrictedCaller_AllowedName_IsStarted_WithoutAnyRead()
	{
		FakeWorkflowStore store = new();
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Ord*"), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body("Orders")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("Orders", client.LastStart!.Value.Name);
		Assert.Equal(0, store.StateReads);
	}

	[Theory]
	[InlineData("Payments")]
	[InlineData("orders")]
	[InlineData("Workflow/EntityCall")]
	public async Task RestrictedCaller_DisallowedName_Is403_AndNothingIsCalled(string name)
	{
		FakeWorkflowStore store = new();
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Ord*", "Workflow/*"), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body(name, "order-1", "Completed")).ConfigureAwait(true);

		// The reserved entity call name keeps the 400 every caller gets; any other disallowed name is a 403.
		Assert.Equal(name == "Workflow/EntityCall" ? HttpStatusCode.BadRequest : HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(client.Calls);
		Assert.Equal(0, store.StateReads);
	}

	[Fact]
	public async Task RestrictedCaller_EmptyList_RefusesEveryName()
	{
		FakeWorkflowStore store = new();
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body("Orders")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_TakenIdOfAHiddenInstance_AnswersAsATakenIdOfAnAllowedOne()
	{
		FakeWorkflowStore hiddenStore = new() { Snapshot = Existing("Secret") };
		FakeWorkflowStore allowedStore = new() { Snapshot = Existing("Orders") };
		FakeWorkflowClient hiddenClient = new() { StartFailure = new WorkflowInstanceAlreadyExistsException("taken") };
		FakeWorkflowClient allowedClient = new() { StartFailure = new WorkflowInstanceAlreadyExistsException("taken") };
		using WorkflowNameTestHost hiddenHost = new(hiddenStore, new FakeWorkflowNameAuthorizer("Orders"), client: hiddenClient);
		using WorkflowNameTestHost allowedHost = new(allowedStore, new FakeWorkflowNameAuthorizer("Orders"), client: allowedClient);

		using HttpResponseMessage hidden = await StartAsync(hiddenHost, Body("Orders", "order-1")).ConfigureAwait(true);
		using HttpResponseMessage allowed = await StartAsync(allowedHost, Body("Orders", "order-1")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, allowed.StatusCode);
		await AssertSameAnswerAsync(allowed, hidden).ConfigureAwait(true);
		Assert.DoesNotContain("Secret", await hidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);

		// Without the option the store replaces nothing, so the create is made, with no permit to replace.
		Assert.Null(hiddenClient.LastStart!.Value.Options?.ReuseIfStatus);
	}

	[Fact]
	public async Task RestrictedCaller_ReuseIfStatus_NeverReachesAHiddenInstance_AndAnswersAsTaken()
	{
		FakeWorkflowStore hiddenStore = new() { Snapshot = Existing("Secret") };
		FakeWorkflowStore allowedStore = new() { Snapshot = Existing("Orders") };
		FakeWorkflowClient hiddenClient = new();
		FakeWorkflowClient allowedClient = new() { StartFailure = new WorkflowInstanceAlreadyExistsException("taken") };
		using WorkflowNameTestHost hiddenHost = new(hiddenStore, new FakeWorkflowNameAuthorizer("Orders"), client: hiddenClient);
		using WorkflowNameTestHost allowedHost = new(allowedStore, new FakeWorkflowNameAuthorizer("Orders"), client: allowedClient);

		using HttpResponseMessage hidden = await StartAsync(hiddenHost, Body("Orders", "order-1", "Completed")).ConfigureAwait(true);
		using HttpResponseMessage taken = await StartAsync(allowedHost, Body("Orders", "order-1")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, hidden.StatusCode);
		await AssertSameAnswerAsync(taken, hidden).ConfigureAwait(true);
		Assert.Empty(hiddenClient.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_ReuseIfStatus_OverAnAllowedOrMissingInstance_IsMadeAsToday()
	{
		FakeWorkflowStore allowedStore = new() { Snapshot = Existing("Orders") };
		FakeWorkflowStore missingStore = new() { Snapshot = null };
		FakeWorkflowClient allowedClient = new();
		FakeWorkflowClient missingClient = new();
		using WorkflowNameTestHost allowedHost = new(allowedStore, new FakeWorkflowNameAuthorizer("Orders"), client: allowedClient);
		using WorkflowNameTestHost missingHost = new(missingStore, new FakeWorkflowNameAuthorizer("Orders"), client: missingClient);

		using HttpResponseMessage replaced = await StartAsync(allowedHost, Body("Orders", "order-1", "Completed")).ConfigureAwait(true);
		using HttpResponseMessage created = await StartAsync(missingHost, Body("Orders", "order-1", "Completed")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, replaced.StatusCode);
		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		Assert.Equal(WorkflowStatus.Completed, allowedClient.LastStart!.Value.Options!.ReuseIfStatus);
		Assert.Equal(WorkflowStatus.Completed, missingClient.LastStart!.Value.Options!.ReuseIfStatus);
	}

	[Theory]
	[InlineData("*")]
	[InlineData("Orders", "*")]
	public async Task UnrestrictedCaller_IsServedAsBefore_WithNoRead(params string[] patterns)
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Secret") };
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(patterns), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body("Anything", "order-1", "Completed")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal(WorkflowStatus.Completed, client.LastStart!.Value.Options!.ReuseIfStatus);
		Assert.Equal(0, store.StateReads);
	}

	[Theory]
	[InlineData("@Payroll@k")]
	[InlineData("@@k")]
	[InlineData("@Payroll@Orders@k")]
	public async Task RestrictedCaller_EntityShapedIdOfAHiddenEntity_Is403_AndNothingIsCalled(string instanceId)
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Payroll") };
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders*"), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body("Orders", instanceId)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(client.Calls);
		Assert.Equal(0, store.StateReads);
	}

	[Fact]
	public async Task RestrictedCaller_EntityShapedIdOfAnAllowedEntity_IsStarted()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new FakeWorkflowStore(), new FakeWorkflowNameAuthorizer("Orders*"), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body("Orders", "@Orders@k")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("@Orders@k", client.LastStart!.Value.InstanceId);
	}

	[Fact]
	public async Task RestrictedCaller_PlainExplicitId_IsStartedAsBefore()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new FakeWorkflowStore(), new FakeWorkflowNameAuthorizer("Orders*"), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body("Orders", "plain-1")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("plain-1", client.LastStart!.Value.InstanceId);
	}

	[Fact]
	public async Task RestrictedCaller_EntityShapedIdOfAHiddenEntity_AnswersAsAnyOtherDisallowedName()
	{
		FakeWorkflowClient hiddenClient = new() { StartFailure = new WorkflowInstanceAlreadyExistsException("taken") };
		FakeWorkflowClient otherClient = new();
		using WorkflowNameTestHost hiddenHost = new(new FakeWorkflowStore(), new FakeWorkflowNameAuthorizer("Orders*"), client: hiddenClient);
		using WorkflowNameTestHost otherHost = new(new FakeWorkflowStore(), new FakeWorkflowNameAuthorizer("Orders*"), client: otherClient);

		// An id that is taken by a hidden entity and one that is free answer alike, so the start cannot probe for the entity.
		using HttpResponseMessage taken = await StartAsync(hiddenHost, Body("Orders", "@Payroll@k")).ConfigureAwait(true);
		using HttpResponseMessage free = await StartAsync(otherHost, Body("Orders", "@Secret@k")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, taken.StatusCode);
		await AssertSameAnswerAsync(taken, free).ConfigureAwait(true);
	}

	[Fact]
	public async Task UnrestrictedCaller_EntityShapedId_IsStartedAsBefore()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new FakeWorkflowStore(), new FakeWorkflowNameAuthorizer("*"), client: client);

		using HttpResponseMessage response = await StartAsync(host, Body("Orders", "@Payroll@k")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("@Payroll@k", client.LastStart!.Value.InstanceId);
	}

	private static async Task AssertSameAnswerAsync(HttpResponseMessage expected, HttpResponseMessage actual)
	{
		Assert.Equal(expected.StatusCode, actual.StatusCode);
		Assert.Equal(Describe(expected), Describe(actual));
		Assert.Equal(
			WithoutTraceId(await expected.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)),
			WithoutTraceId(await actual.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)));
	}

	private static List<string> Describe(HttpResponseMessage response)
		=> [.. response.Headers.Concat(response.Content.Headers)
			.Where(static header => !string.Equals(header.Key, "Date", StringComparison.OrdinalIgnoreCase))
			.OrderBy(static header => header.Key, StringComparer.OrdinalIgnoreCase)
			.Select(static header => $"{header.Key}: {string.Join(",", header.Value)}")];

	private static string WithoutTraceId(string body) => TraceIdPattern().Replace(body, "\"traceId\":\"\"");

	[GeneratedRegex("\"traceId\":\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TraceIdPattern();
}
