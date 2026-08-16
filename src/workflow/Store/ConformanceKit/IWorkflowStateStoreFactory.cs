// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Creates the pair of stores <see cref="WorkflowStateStoreConformanceTests"/> runs against: one bound to
/// <see cref="IWorkflowStateStore"/> alone (the system under test — every assertion in the kit calls only this one),
/// and one bound to the full <see cref="IWorkflowStore"/> aggregate (used purely to seed data and manage the task
/// hub's lifecycle, since <see cref="IWorkflowStateStore"/> alone has no create/checkpoint/lifecycle members of its
/// own).
/// </summary>
/// <remarks>
/// A provider that only ever offers the full aggregate returns the same instance for both members of the tuple —
/// see <c>PostgreSqlWorkflowStateStoreFactory</c>. A provider whose state facet is a genuinely separate,
/// independently-constructible class (see <c>PostgreSqlWorkflowStateStore</c>) returns two distinct instances sharing the
/// same underlying storage — see <c>PostgreSqlWorkflowStateStoreOnlyFactory</c>. Running the same conformance suite
/// against both is what proves the state/transport split is a real implementation seam, not just an interface
/// split on paper.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Implemented by a concrete provider's own test project, outside this assembly.")]
public interface IWorkflowStateStoreFactory
{
	/// <summary>
	/// Creates the store pair for a fresh, isolated task hub.
	/// </summary>
	/// <param name="hubName">The task hub name — unique per test, so tests never interfere with each other.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>
	/// <c>UnderTest</c>: the store every assertion in the kit calls. <c>Seeder</c>: the full store used to create
	/// and checkpoint data and to manage the task hub's lifecycle. <c>Seeder</c> is ready for
	/// <see cref="IWorkflowStoreLifecycle.CreateIfNotExistsAsync"/>; <c>UnderTest</c> needs no separate lifecycle call.
	/// </returns>
	Task<(IWorkflowStateStore UnderTest, IWorkflowStore Seeder)> CreateAsync(string hubName, CancellationToken cancellationToken = default);
}
