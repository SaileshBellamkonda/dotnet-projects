// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the entity list, total, by-address reads and cleanup report show a restricted caller only allowed names.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: lists, totals and the cleanup report ask the store to filter
/// (so a store that does not declare it can is refused); a read by address checks the entity name in the route before
/// the store is read and answers a hidden entity exactly as one that does not exist. An entity name holds no
/// <c>@</c> and a key may, so the name the check reads is the one the store will see, and a key cannot pass for a name.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameEntityReadTests
{
	private const string CLEANUP_BODY = """{"releaseOrphanedLocks":true,"removeEmptyEntities":false}""";

	private static readonly string[] _callerPatterns = ["Counter*", "Pay?"];

	private static WorkflowEntityMetadata Entity(string name, string key)
		=> new() { InstanceId = EntityInstanceId.Format(name, key), LastModifiedTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), State = "1" };

	[Fact]
	public async Task RestrictedCaller_List_PassesExactlyTheCallersPatterns_ToThePageAndTheTotal()
	{
		NameFilteringWorkflowStore store = new() { EntityCount = 5 };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.GetAsync("default/entities?includeTotal=true", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("5", Assert.Single(response.Headers.GetValues("X-Total-Count")));
		Assert.Equal(_callerPatterns, store.LastEntityQuery!.AllowedNamePatterns);
		Assert.Equal(_callerPatterns, store.LastEntityCountQuery!.AllowedNamePatterns);
	}

	[Fact]
	public async Task RestrictedCaller_List_WithAnEmptyList_PassesAnEmptyListNotNull()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.GetAsync("default/entities", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotNull(store.LastEntityQuery!.AllowedNamePatterns);
		Assert.Empty(store.LastEntityQuery.AllowedNamePatterns);
	}

	[Fact]
	public async Task RestrictedCaller_ListAndCleanupReport_OnAStoreWithoutTheMarker_AreRefused_AndTheStoreIsNotAsked()
	{
		RecordingWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage list = await host.GetAsync("default/entities?includeTotal=true", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);
		using HttpResponseMessage cleanup = await host.PostAsync("default/entities/cleanup", WorkflowApiPolicies.ENTITIES_CLEAN, CLEANUP_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, cleanup.StatusCode);
		Assert.Null(store.LastEntityQuery);
		Assert.Null(store.LastEntityCountQuery);
		Assert.Null(store.LastCleanupRequest);
	}

	[Fact]
	public async Task RestrictedCaller_CleanupReport_PassesTheCallersPatterns_NotWhatTheBodySays()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.PostAsync(
			"default/entities/cleanup",
			WorkflowApiPolicies.ENTITIES_CLEAN,
			"""{"releaseOrphanedLocks":true,"removeEmptyEntities":false,"allowedNamePatterns":["*"]}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(_callerPatterns, store.LastCleanupRequest!.AllowedNamePatterns);
	}

	[Theory]
	[InlineData("*")]
	[InlineData("Counter", "*")]
	public async Task UnrestrictedCaller_PassesNoPatterns_OnEveryRoute_EvenOnAStoreWithoutTheMarker(params string[] patterns)
	{
		RecordingWorkflowStore store = new() { Entity = Entity("Counter", "k1") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(patterns));

		using HttpResponseMessage list = await host.GetAsync("default/entities?includeTotal=true", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);
		using HttpResponseMessage cleanup = await host.PostAsync("default/entities/cleanup", WorkflowApiPolicies.ENTITIES_CLEAN, CLEANUP_BODY).ConfigureAwait(true);
		using HttpResponseMessage entity = await host.GetAsync("default/entities/Counter/k1", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);
		using HttpResponseMessage backlog = await host.GetAsync("default/entities/Counter/backlog/k1", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.All(new[] { list, cleanup, entity, backlog }, static response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
		Assert.Null(store.LastEntityQuery!.AllowedNamePatterns);
		Assert.Null(store.LastEntityCountQuery!.AllowedNamePatterns);
		Assert.Null(store.LastCleanupRequest!.AllowedNamePatterns);
		Assert.Equal("@Counter@k1", store.LastEntityInstanceId);
	}

	[Theory]
	[InlineData("default/entities/Counter/k1")]
	[InlineData("default/entities/@Counter/k1")]
	[InlineData("default/entities/Counter/backlog/k1")]
	public async Task RestrictedCaller_AllowedEntity_IsServed(string route)
	{
		NameFilteringWorkflowStore store = new() { Entity = Entity("Counter", "k1") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Counter*"));

		using HttpResponseMessage response = await host.GetAsync(route, WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("@Counter@k1", store.LastEntityInstanceId);
	}

	[Theory]
	[InlineData("default/entities/Counter/k1")]
	[InlineData("default/entities/Counter/backlog/k1")]
	public async Task RestrictedCaller_HiddenEntity_IsAnsweredAsAMissingOne_AndNoDataIsRead(string route)
	{
		ArgumentNullException.ThrowIfNull(route);

		NameFilteringWorkflowStore hidden = new() { Entity = Entity("Counter", "k1") };
		NameFilteringWorkflowStore missing = new() { Entity = null };
		using WorkflowNameTestHost hiddenHost = new(hidden, new FakeWorkflowNameAuthorizer("Pay*"));
		using WorkflowNameTestHost missingHost = new(missing, new FakeWorkflowNameAuthorizer("Pay*"));

		using HttpResponseMessage hiddenResponse = await hiddenHost.GetAsync(route, WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);
		using HttpResponseMessage missingResponse = await missingHost.GetAsync(route.Replace("Counter", "Payment", StringComparison.Ordinal), WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);
		using HttpResponseMessage hiddenMissingName = await hiddenHost.GetAsync(route.Replace("Counter", "Other", StringComparison.Ordinal), WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		// A hidden name and an allowed name that is not there answer alike, and the store never sees the hidden one.
		Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
		Assert.Equal(missingResponse.StatusCode, hiddenResponse.StatusCode);
		Assert.Equal(Describe(missingResponse), Describe(hiddenResponse));
		Assert.Equal(
			WithoutTraceId(await missingResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)),
			WithoutTraceId(await hiddenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)));
		Assert.Equal(HttpStatusCode.NotFound, hiddenMissingName.StatusCode);
		Assert.Null(hidden.LastEntityInstanceId);
	}

	[Theory]
	[InlineData("default/entities/Counter/k1")]
	[InlineData("default/entities/Counter/backlog/k1")]
	public async Task RestrictedCaller_EmptyList_HidesEveryEntity(string route)
	{
		NameFilteringWorkflowStore store = new() { Entity = Entity("Counter", "k1") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.GetAsync(route, WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Null(store.LastEntityInstanceId);
	}

	[Fact]
	public async Task RestrictedCaller_KeyWithAnAtSign_CannotPassForPartOfTheName()
	{
		// Name "a", key "b@c": the id is @a@b@c, whose entity name is "a". The patterns for "b@c" and "a@b" name nothing the entity is called.
		NameFilteringWorkflowStore store = new() { Entity = Entity("a", "b@c") };
		using WorkflowNameTestHost hiddenHost = new(store, new FakeWorkflowNameAuthorizer("b@c", "a@b", "a@b*", "b*"));

		using HttpResponseMessage hidden = await hiddenHost.GetAsync("default/entities/a/b@c", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
		Assert.Null(store.LastEntityInstanceId);

		NameFilteringWorkflowStore allowed = new() { Entity = Entity("a", "b@c") };
		using WorkflowNameTestHost allowedHost = new(allowed, new FakeWorkflowNameAuthorizer("a"));

		using HttpResponseMessage served = await allowedHost.GetAsync("default/entities/a/b@c", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, served.StatusCode);
		Assert.Equal("@a@b@c", allowed.LastEntityInstanceId);
	}

	[Theory]
	[InlineData("default/entities/a%40b/c")]
	[InlineData("default/entities/@@a/c")]
	public async Task RestrictedCaller_NameWithAnAtSign_IsRefusedAsBeforeAndNeverReachesTheStore(string route)
	{
		NameFilteringWorkflowStore store = new() { Entity = Entity("a", "c") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*@*", "a*"));

		using HttpResponseMessage response = await host.GetAsync(route, WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastEntityInstanceId);
	}

	[Fact]
	public async Task RestrictedCaller_EntityCallName_IsNeverAllowed()
	{
		NameFilteringWorkflowStore store = new() { Entity = Entity("Counter", "k1") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Workflow/*"));

		using HttpResponseMessage response = await host.GetAsync("default/entities/Workflow%2FEntityCall/k1", WorkflowApiPolicies.ENTITIES_READ).ConfigureAwait(true);

		Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(store.LastEntityInstanceId);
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
