// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Creates the store pair <see cref="Conformance.WorkflowStateStoreConformanceTests"/> runs against — the same
/// instance for both, since <see cref="HttpWorkflowStore"/> is the one class implementing the full
/// <see cref="IWorkflowStore"/> aggregate, with no separate state-only type to run a second time against, the way
/// <c>PostgreSqlWorkflowStateStoreOnlyFactory</c> exercises the PostgreSQL provider's independently-constructible
/// state facet.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
internal sealed class HttpWorkflowStateStoreFactory(PostgreSqlContainerFixture fixture) : IWorkflowStateStoreFactory
{
	/// <inheritdoc/>
	public async Task<(IWorkflowStateStore UnderTest, IWorkflowStore Seeder)> CreateAsync(string hubName, CancellationToken cancellationToken = default)
	{
		HttpWorkflowStore store = await HttpWorkflowStoreProvisioning.CreateStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(false);
		return (store, store);
	}
}
