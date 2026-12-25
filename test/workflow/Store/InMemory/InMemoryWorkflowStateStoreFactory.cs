// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Creates the store pair of the state store suite. The in-memory store is one class, so both members are one instance.
/// </summary>
internal sealed class InMemoryWorkflowStateStoreFactory : IWorkflowStateStoreFactory
{
	private readonly InMemoryWorkflowStoreFactory _storeFactory = new();

	/// <inheritdoc />
	public async Task<(IWorkflowStateStore UnderTest, IWorkflowStore Seeder)> CreateAsync(string hubName, CancellationToken cancellationToken = default)
	{
		IWorkflowStore store = await _storeFactory.CreateStoreAsync(hubName, cancellationToken).ConfigureAwait(false);
		return (store, store);
	}
}
