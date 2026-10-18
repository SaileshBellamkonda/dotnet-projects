// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using EntityCleanupRequest = GoldBull.Workflow.Store.EntityCleanupRequest;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves that parking an entity's batch leaves the entity as it was, against a real, running
/// <see cref="WorkflowWorker"/> and a real PostgreSQL database.
/// </summary>
/// <remarks>
/// Whether an entity exists is read in SQL from the custom status its last checkpoint published, and the empty-entity
/// cleanup deletes what carries none, so only a real store shows what a parked batch does to them.
/// </remarks>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EntityParkingRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);

	// Set once the entity exists, so that the next batch cannot construct it and is parked.
	private volatile bool _unavailable;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ParkedBatch_KeepsTheEntity_AndEmptyEntityCleanupLeavesIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));

		using IHost workerHost = BuildWorkerHost($"entity-parking-{Guid.NewGuid():N}");
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			IWorkflowClient client = workerHost.Services.GetRequiredService<IWorkflowClient>();
			IWorkflowEntityStore entities = (IWorkflowEntityStore)workerHost.Services.GetRequiredService<IWorkflowStore>();

			await client.SignalEntityAsync(instanceId, "add", 5, cancellationToken: ct).ConfigureAwait(true);
			await WaitUntilAsync(
				async () => (await entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true))?.State is not null,
				ct).ConfigureAwait(true);

			_unavailable = true;
			await client.SignalEntityAsync(instanceId, "add", 10, cancellationToken: ct).ConfigureAwait(true);

			// Parking consumes the batch, so an empty backlog says that its checkpoint has been written.
			await WaitUntilAsync(
				async () => (await entities.ListEntityBacklogAsync(instanceId, 1, ct).ConfigureAwait(true)).Count == 0,
				ct).ConfigureAwait(true);

			WorkflowEntityMetadata? entity = await entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true);
			Assert.NotNull(entity);
			Assert.Contains(":5", entity.State, StringComparison.Ordinal);

			EntityCleanupResult cleanup = await entities.ListEntitiesForCleanupAsync(
				new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true },
				ct).ConfigureAwait(true);
			Assert.DoesNotContain(instanceId, cleanup.EmptyEntityInstanceIds, StringComparer.Ordinal);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	private static async Task WaitUntilAsync(Func<Task<bool>> isDone, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow + _pollTimeout;
		while (!await isDone().ConfigureAwait(true))
		{
			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"Condition not met within {_pollTimeout}.");
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(true);
		}
	}

	private IHost BuildWorkerHost(string hubName)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddSingleton(fixture.DataSource);
		builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = hubName);
		builder.Services.AddWorkflowClient();
		builder.Services.AddWorkflowWorker(workerBuilder => workerBuilder.AddEntity(
			_ => _unavailable ? throw new InvalidOperationException("The entity cannot be constructed.") : new CounterEntity(),
			"counter"));

		return builder.Build();
	}
}
