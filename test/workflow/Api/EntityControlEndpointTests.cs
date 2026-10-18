// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the force-release endpoint orchestrates <see cref="IWorkflowEntityStore"/> and <see cref="IWorkflowClient"/>
/// correctly: it reads the entity's current holder from the store and forwards that resolved value to the
/// client, never a caller-supplied one.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EntityControlEndpointTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForceReleaseLock_UnknownEntity_Is404()
	{
		FakeWorkflowStore store = new() { Entity = null };
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/counter/forceReleaseLock/a", UriKind.Relative), new { }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForceReleaseLock_EntityNotLocked_Is400()
	{
		FakeWorkflowStore store = new()
		{
			Entity = new WorkflowEntityMetadata { InstanceId = "@counter@a", LastModifiedTime = DateTime.UtcNow, LockedBy = null },
		};
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/counter/forceReleaseLock/a", UriKind.Relative), new { }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForceReleaseLock_EntityLocked_ForwardsTheResolvedHolder_AndIsAccepted()
	{
		FakeWorkflowStore store = new()
		{
			Entity = new WorkflowEntityMetadata { InstanceId = "@counter@a", LastModifiedTime = DateTime.UtcNow, LockedBy = "holder-1" },
		};
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/counter/forceReleaseLock/a", UriKind.Relative), new { reason = "stuck" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

		// Proves orchestration, not just success: the handler read the store's resolved holder ("holder-1") and
		// forwarded exactly that, never a value the caller supplied — there is no such value in the request body.
		Assert.Equal("forceReleaseLock:@counter@a:holder-1:stuck", Assert.Single(client.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForceReleaseLock_MalformedEntityName_Is400()
	{
		FakeWorkflowStore store = new();
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/@@counter/forceReleaseLock/a", UriKind.Relative), new { }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(client.Calls);
	}
}
