// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Registers the in-memory <see cref="IWorkflowStore"/> implementation in the dependency injection container.
/// </summary>
public static class WorkflowStoreInMemoryServiceCollectionExtensions
{
	/// <summary>
	/// Adds an in-memory <see cref="IWorkflowStore"/> for one task hub.
	/// </summary>
	/// <param name="services">The service collection to add the store to.</param>
	/// <param name="configureOptions">Sets the options of the store. <see cref="InMemoryWorkflowStoreOptions.HubName"/> is required.</param>
	/// <param name="serviceKey">The key of a keyed registration, or <see langword="null"/> for the unkeyed one.</param>
	/// <returns>The same service collection, so that calls can be chained.</returns>
	/// <exception cref="NotImplementedException">The registration is not implemented yet.</exception>
	public static IServiceCollection AddInMemoryWorkflowStore(
		this IServiceCollection services,
		Action<InMemoryWorkflowStoreOptions> configureOptions,
		string? serviceKey = null)
		=> throw new NotImplementedException();
}
