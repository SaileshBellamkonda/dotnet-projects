// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that terminate, rewind, suspend, resume and raise event act only on instances a restricted caller may see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: the instance is looked up first, and a hidden or missing one
/// answers with the same 404 before any message is sent, so the client records no call. An unrestricted caller keeps
/// today's answer, which accepts a message for an id that holds nothing (202); a restricted caller gets 404 for a
/// missing id too, since that is what keeps it from telling a hidden instance from a missing one.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameControlTests
{
	private const string INSTANCE = "default/workflows/order-1";

	/// <summary>The routes: terminate, rewind, suspend, resume and raise event.</summary>
	public static TheoryData<string> Routes => ["terminate", "rewind", "suspend", "resume", "raiseEvent"];

	private static string Path(string route, string instance = INSTANCE)
		=> route == "raiseEvent" ? $"{instance}/raiseEvent/go" : $"{instance}/{route}";

	private static string Scope(string route)
		=> route == "raiseEvent" ? WorkflowApiPolicies.WORKFLOWS_RAISE_EVENT : WorkflowApiPolicies.WORKFLOWS_CONTROL;

	private static string Body(string route) => route == "raiseEvent" ? """{"a":1}""" : """{"reason":"why"}""";

	private static WorkflowSnapshot Existing(string name, string instanceId = "order-1")
		=> RunFixtures.Snapshot(WorkflowStatus.Running, instanceId) with { Name = name };

	private static Task<HttpResponseMessage> SendAsync(WorkflowNameTestHost host, string route, string instance = INSTANCE)
		=> host.PostAsync(Path(route, instance), Scope(route), Body(route));

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task RestrictedCaller_AllowedInstance_PassesTheCall(string route)
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Orders") };
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Ord*"), client: client);

		using HttpResponseMessage response = await SendAsync(host, route).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Single(client.Calls);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task RestrictedCaller_HiddenInstance_IsAnsweredAsAMissingOne_AndNoCallIsMade(string route)
	{
		FakeWorkflowStore hiddenStore = new() { Snapshot = Existing("Secret") };
		FakeWorkflowStore missingStore = new() { Snapshot = null };
		FakeWorkflowClient hiddenClient = new();
		FakeWorkflowClient missingClient = new();
		using WorkflowNameTestHost hiddenHost = new(hiddenStore, new FakeWorkflowNameAuthorizer("Orders"), client: hiddenClient);
		using WorkflowNameTestHost missingHost = new(missingStore, new FakeWorkflowNameAuthorizer("Orders"), client: missingClient);

		using HttpResponseMessage hidden = await SendAsync(hiddenHost, route).ConfigureAwait(true);
		using HttpResponseMessage missing = await SendAsync(missingHost, route).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		Assert.Equal(missing.StatusCode, hidden.StatusCode);
		Assert.Equal(Describe(missing), Describe(hidden));
		Assert.Equal(
			WithoutTraceId(await missing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)),
			WithoutTraceId(await hidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)));
		Assert.Empty(hiddenClient.Calls);
		Assert.Empty(missingClient.Calls);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task RestrictedCaller_EmptyList_HidesEveryInstance(string route)
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Orders") };
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), client: client);

		using HttpResponseMessage response = await SendAsync(host, route).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[InlineData("terminate")]
	[InlineData("suspend")]
	public async Task RestrictedCaller_EntityWithAHiddenEntityName_IsHidden(string route)
	{
		string entityId = EntityInstanceId.Format("Counter", "k1");
		FakeWorkflowStore store = new() { Snapshot = Existing("Orders", entityId) };
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), client: client);

		using HttpResponseMessage response = await SendAsync(host, route, $"default/workflows/{Uri.EscapeDataString(entityId)}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_RaiseEventAtAnEntityId_KeepsTheEntityRefusal_WhateverTheEntityIs()
	{
		// The 409 follows from the shape of the id alone, so it says nothing about a hidden entity.
		string hiddenId = EntityInstanceId.Format("Counter", "k1");
		string missingId = EntityInstanceId.Format("Gone", "k2");
		FakeWorkflowStore store = new() { Snapshot = Existing("Counter", hiddenId) };
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), client: client);

		using HttpResponseMessage hidden = await SendAsync(host, "raiseEvent", $"default/workflows/{Uri.EscapeDataString(hiddenId)}").ConfigureAwait(true);
		using HttpResponseMessage missing = await SendAsync(host, "raiseEvent", $"default/workflows/{Uri.EscapeDataString(missingId)}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, hidden.StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, missing.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task UnrestrictedCaller_IsServedAsBefore_AnIdThatHoldsNothingIsStillAccepted_WithNoRead(string route)
	{
		FakeWorkflowStore store = new() { Snapshot = null };
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"), client: client);

		using HttpResponseMessage response = await SendAsync(host, route).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Single(client.Calls);
		Assert.Equal(0, store.StateReads);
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
