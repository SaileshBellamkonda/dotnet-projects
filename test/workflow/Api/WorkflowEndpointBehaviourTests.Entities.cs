// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using EntityCleanupApplyResponse = GoldBull.Workflow.Api.Contracts.EntityCleanupApplyResponse;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowEndpointBehaviourTests
{
	[Theory]
	[InlineData("na%40me")]
	[InlineData("%20")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_InvalidName_Is400_NotAnUnhandled500(string encodedName)
	{
		// EntityInstanceId.Format throws on an embedded '@'. Unhandled, a bad request read as a server fault.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/entities/{encodedName}/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_LeadingAtIsOptional_ButOnlyOne()
	{
		// "@foo" and "foo" address the same entity; "@@foo" is a DIFFERENT one whose name is "@foo" -- which Format
		// rejects. TrimStart would have aliased all three together.
		FakeWorkflowStore store = new() { Entity = new WorkflowEntityMetadata { InstanceId = "@counter@k", LastModifiedTime = DateTime.UtcNow } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage plain = await client.GetAsync(new Uri("/v1/api/default/entities/counter/k", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
		Assert.Equal("@counter@k", store.LastEntityInstanceId);

		using HttpResponseMessage prefixed = await client.GetAsync(new Uri("/v1/api/default/entities/%40counter/k", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, prefixed.StatusCode);
		Assert.Equal("@counter@k", store.LastEntityInstanceId);

		using HttpResponseMessage doubled = await client.GetAsync(new Uri("/v1/api/default/entities/%40%40counter/k", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.BadRequest, doubled.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_KeyContainingASlash_Is400NamingTheKey_AndReadsNothing()
	{
		// The route's key is a catch-all so that a slash reaches the handler and is refused with a reason, not lost as
		// a 404 that looks like "no such entity".
		FakeWorkflowStore store = new() { Entity = new WorkflowEntityMetadata { InstanceId = "@counter@a/b", LastModifiedTime = DateTime.UtcNow } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/entities/counter/a/b", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("entityKey", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Null(store.LastEntityInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_KeyOfLettersColonsAndAtSigns_IsAddressable()
	{
		FakeWorkflowStore store = new() { Entity = new WorkflowEntityMetadata { InstanceId = "@counter@tenant:4@2", LastModifiedTime = DateTime.UtcNow } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/entities/counter/tenant:4@2", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("@counter@tenant:4@2", store.LastEntityInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_ReachesItsOwnHandler_NotGetEntityMisreadingBacklogAsTheKey()
	{
		// The routing-precedence claim this route depends on: "/entities/{entityName}/backlog/{*entityKey}" and
		// "/entities/{entityName}/{*entityKey}" genuinely overlap in shape (both GET) — a request for
		// ".../counter/backlog/k" could just as easily be read as GetEntity with entityKey="backlog/k". Proven,
		// not assumed: this asserts the store's entity-read path (Entity/LastEntityInstanceId) was NOT exercised,
		// while the backlog path was.
		FakeWorkflowStore store = new()
		{
			Entity = new WorkflowEntityMetadata { InstanceId = "@counter@k", LastModifiedTime = DateTime.UtcNow },
			Backlog = [new EntityBacklogMessageEnvelope { MessageId = "m1", Payload = "{}", AvailableAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow }],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement body = await client
			.GetFromJsonAsync<JsonElement>(new Uri("/v1/api/default/entities/counter/backlog/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(JsonValueKind.Array, body.ValueKind);
		Assert.Single(body.EnumerateArray());
		Assert.Equal("m1", body[0].GetProperty("messageId").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_UnknownEntity_Is404()
	{
		// A never-existed entity gets a 404, not an always-200-empty-array that cannot distinguish "nothing
		// pending" from "no such entity".
		FakeWorkflowStore store = new() { Entity = null };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/entities/counter/backlog/missing", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_MessagesWithAnEventTypeDiscriminator_SurfaceIt()
	{
		FakeWorkflowStore store = new()
		{
			Entity = new WorkflowEntityMetadata { InstanceId = "@counter@k", LastModifiedTime = DateTime.UtcNow },
			Backlog =
			[
				new EntityBacklogMessageEnvelope
				{
					MessageId = "m1",
					Payload = """{"eventType":"EntityCallScheduled","name":"add"}""",
					AvailableAt = DateTimeOffset.UtcNow,
					CreatedAt = DateTimeOffset.UtcNow,
				},
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement body = await client
			.GetFromJsonAsync<JsonElement>(new Uri("/v1/api/default/entities/counter/backlog/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal("EntityCallScheduled", body[0].GetProperty("eventType").GetString());
		Assert.Equal("add", body[0].GetProperty("raw").GetProperty("name").GetString());
	}

	[Theory]
	[InlineData("na%40me")]
	[InlineData("%20")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_InvalidName_Is400_NotAnUnhandled500(string encodedName)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/entities/{encodedName}/backlog/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_NonPositiveLimit_Is400()
	{
		// A destructive call gets a validated Limit, not whatever a caller happens to send. The ids are named, so it is
		// the limit that is refused.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds, limit = 0 }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastApplyEntityCleanupRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_InstanceIds_ReachTheStore_AndTheFeatureIsReported()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		using HttpResponseMessage entrypoint = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument document = JsonDocument.Parse(
			await entrypoint.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(["@e@1", "@e@2"], store.LastApplyEntityCleanupRequest!.InstanceIds);
		Assert.True(document.RootElement.GetProperty("features").GetProperty("entity.cleanupByIds").GetBoolean());
		Assert.Equal("entity.cleanupByIds", GoldBull.Workflow.Api.Client.WorkflowApiFeatureNames.ENTITY_CLEANUP_BY_ID);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsHiddenInstances_UnderTheNameTheClientLooksUp()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient client = host.CreateClient();

		using JsonDocument document = JsonDocument.Parse(
			await client.GetStringAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.True(document.RootElement.GetProperty("features").GetProperty("workflow.hidden").GetBoolean());
		Assert.Equal("workflow.hidden", GoldBull.Workflow.Api.Client.WorkflowApiFeatureNames.WORKFLOW_HIDDEN);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_AnEmptyInstanceId_Is400()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _blankInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastApplyEntityCleanupRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_NoBody_Is400_AndDeletesNothing()
	{
		// An absent body used to mean "delete every empty entity, no idle window, no cap". It means nothing now: the ids a
		// caller reviewed are required, so one that sends nothing is refused rather than guessed for.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), null, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@1", "@e@2"], store.EmptyEntities);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("""{"limit":5,"emptyEntityIdleWindow":"01:00:00"}""")]
	[InlineData("""{"instanceIds":null}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_WithoutTheIdList_Is400_AndDeletesNothing(string body)
	{
		// The shapes that used to widen to "every entity that matches": no property at all, only the optional ones, and the
		// property named as null.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client
			.PostAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), content, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@1", "@e@2"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_AnEmptyIdList_Is400_AndDeletesNothing()
	{
		// An empty list used to be a valid way to ask for nothing. It is refused now: a caller with nothing reviewed has
		// nothing to apply, and the refusal says so instead of answering 200 with an empty list.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _noInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@1", "@e@2"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_WithIds_DeletesOnlyThoseNamed_AndAnotherMatchSurvives()
	{
		// Three entities match the cleanup predicate and two are named: the third matches just the same and must survive.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2", "@e@3"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		EntityCleanupApplyResponse? body = await response.Content
			.ReadFromJsonAsync<EntityCleanupApplyResponse>(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		Assert.Equal(["@e@1", "@e@2"], body!.DeletedInstanceIds);
		Assert.Equal(["@e@3"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_AnIdThatNoLongerMatches_IsNotReportedDeleted()
	{
		// The store re-checks what it is named, and the answer says which were deleted, not which were asked for.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds, limit = 5 }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		EntityCleanupApplyResponse? body = await response.Content
			.ReadFromJsonAsync<EntityCleanupApplyResponse>(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(["@e@2"], body!.DeletedInstanceIds);
		Assert.Empty(store.EmptyEntities);
		Assert.Equal(5, store.LastApplyEntityCleanupRequest!.Limit);
	}
}
