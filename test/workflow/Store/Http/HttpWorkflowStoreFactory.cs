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
	/// <inheritdoc/>
	public TimeSpan LeaseDuration => HttpWorkflowStoreProvisioning.LeaseDuration;

	/// <inheritdoc/>
	public async Task<IWorkflowStore> CreateStoreAsync(string hubName, CancellationToken cancellationToken = default)
		=> await HttpWorkflowStoreProvisioning.CreateStoreAsync(fixture, hubName, cancellationToken).ConfigureAwait(false);
}
