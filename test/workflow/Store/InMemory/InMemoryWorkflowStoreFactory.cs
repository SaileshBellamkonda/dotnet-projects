// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Creates the in-memory stores the conformance kit runs against.
/// </summary>
internal sealed class InMemoryWorkflowStoreFactory : IWorkflowStoreFactory
{
	/// <inheritdoc />
	/// <remarks>Short, because the lease cases of the kit wait for a lease to run out.</remarks>
	public TimeSpan LeaseDuration { get; } = TimeSpan.FromSeconds(2);

	/// <inheritdoc />
	public Task<IWorkflowStore> CreateStoreAsync(string hubName, CancellationToken cancellationToken = default)
		=> Task.FromResult<IWorkflowStore>(new InMemoryWorkflowStore(new InMemoryWorkflowStoreOptions
		{
			HubName = hubName,
			LeaseDuration = LeaseDuration,
		}));
}
