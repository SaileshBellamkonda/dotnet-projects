// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Creates <see cref="HttpWorkflowStore"/> instances for the <see cref="Conformance.WorkflowStoreConformanceTests"/>
/// kit — see <see cref="HttpWorkflowStoreProvisioning"/> for how each one is provisioned.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
internal sealed class HttpWorkflowStoreFactory(PostgreSqlContainerFixture fixture) : IWorkflowStoreFactory
{
	private readonly Dictionary<string, ProvisionedHttpWorkflowStore> _stores = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	public TimeSpan LeaseDuration => HttpWorkflowStoreProvisioning.LeaseDuration;

	/// <inheritdoc/>
	public async Task<IWorkflowStore> CreateStoreAsync(string hubName, CancellationToken cancellationToken = default)
	{
		ProvisionedHttpWorkflowStore provisioned = await HttpWorkflowStoreProvisioning.CreateProvisionedStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(false);
		_stores[hubName] = provisioned;
		return provisioned.Store;
	}

	/// <summary>Gets the store the API of a hub this factory created serves it with.</summary>
	/// <param name="hubName">The task hub of a store <see cref="CreateStoreAsync"/> returned.</param>
	/// <returns>The store behind the store plane.</returns>
	public IWorkflowStore GetServedStore(string hubName) => _stores[hubName].ServedStore;
}
