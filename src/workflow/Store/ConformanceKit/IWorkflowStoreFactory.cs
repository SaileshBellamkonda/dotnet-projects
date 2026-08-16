// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Creates <see cref="IWorkflowStore"/> instances for the conformance kit to run against, and exposes the facts about
/// a provider's configuration the kit needs to write meaningful lease-expiry assertions.
/// </summary>
/// <remarks>
/// A concrete provider's test project implements this once (for example, <c>PostgreSqlWorkflowStoreFactory</c>,
/// backed by a Testcontainers-managed instance) and every test in <see cref="WorkflowStoreConformanceTests"/> runs
/// against it for free.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Implemented by a concrete provider's own test project, outside this assembly.")]
public interface IWorkflowStoreFactory
{
	/// <summary>
	/// Gets the lease duration stores created by this factory use — long enough that a test can renew well before
	/// expiry, short enough that a test can wait past it without an unreasonable delay.
	/// </summary>
	TimeSpan LeaseDuration { get; }

	/// <summary>
	/// Creates a store bound to a fresh, isolated task hub.
	/// </summary>
	/// <param name="hubName">The task hub name — unique per test, so tests never interfere with each other.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>A store ready for <see cref="IWorkflowStoreLifecycle.CreateIfNotExistsAsync"/>.</returns>
	Task<IWorkflowStore> CreateStoreAsync(string hubName, CancellationToken cancellationToken = default);
}
