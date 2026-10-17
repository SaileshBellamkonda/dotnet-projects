// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Supplies the full <see cref="PostgreSqlWorkflowStore"/> aggregate as both halves of
/// <see cref="IWorkflowStateStoreFactory"/>'s pair — the baseline run of <see cref="WorkflowStateStoreConformanceTests"/>,
/// proving the query/purge suite passes through the same store every other conformance test in this project
/// already exercises. See <see cref="PostgreSqlWorkflowStateStoreOnlyFactory"/> for the second run, against a bare state
/// facet.
/// </summary>
/// <param name="dataSource">The shared data source, from <see cref="PostgreSqlContainerFixture.DataSource"/>.</param>
internal sealed class PostgreSqlWorkflowStateStoreFactory(NpgsqlDataSource dataSource) : IWorkflowStateStoreFactory
{
	/// <inheritdoc/>
	public Task<(IWorkflowStateStore UnderTest, IWorkflowStore Seeder)> CreateAsync(string hubName, CancellationToken cancellationToken = default)
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = hubName,
			EnableListenNotify = false,
		};

		PostgreSqlWorkflowStore store = new(dataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		return Task.FromResult<(IWorkflowStateStore, IWorkflowStore)>((store, store));
	}
}

/// <summary>
/// Supplies a bare, directly-constructed <see cref="PostgreSqlWorkflowStateStore"/> as <c>UnderTest</c> — a genuinely
/// separate instance from the <see cref="PostgreSqlWorkflowStore"/> used only to seed data and manage the task hub's
/// lifecycle, sharing the same underlying <see cref="NpgsqlDataSource"/> and task hub name. Running
/// <see cref="WorkflowStateStoreConformanceTests"/> against this factory is the concrete proof that the store SPI's
/// state/transport split (see <see cref="IWorkflowStateStore"/>'s remarks) is a real implementation seam: these
/// tests pass with no claim/lease/queue machinery anywhere in reach of the store under test.
/// </summary>
/// <param name="dataSource">The shared data source, from <see cref="PostgreSqlContainerFixture.DataSource"/>.</param>
internal sealed class PostgreSqlWorkflowStateStoreOnlyFactory(NpgsqlDataSource dataSource) : IWorkflowStateStoreFactory
{
	/// <inheritdoc/>
	public Task<(IWorkflowStateStore UnderTest, IWorkflowStore Seeder)> CreateAsync(string hubName, CancellationToken cancellationToken = default)
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = hubName,
			EnableListenNotify = false,
		};

		IWorkflowStateStore stateStore = new PostgreSqlWorkflowStateStore(dataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStateStore>.Instance);
		IWorkflowStore seeder = new PostgreSqlWorkflowStore(dataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		return Task.FromResult((stateStore, seeder));
	}
}
