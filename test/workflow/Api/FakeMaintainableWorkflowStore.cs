// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that also offers the maintenance facet, for the admin maintenance route.
/// </summary>
/// <remarks>A type of its own so that the plain fake stays a store without maintenance, like the HTTP provider.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Instantiated directly by test classes in this assembly; public for consistency with the other Fake* fixtures.")]
public sealed class FakeMaintainableWorkflowStore : FakeWorkflowStore, IWorkflowStoreMaintenance
{
	/// <summary>Gets or sets what <see cref="RunMaintenanceAsync"/> answers: <see langword="false"/> scripts a round already running.</summary>
	public bool MaintenanceRuns { get; set; } = true;

	/// <summary>Gets the number of times <see cref="RunMaintenanceAsync"/> was called.</summary>
	public int MaintenanceCalls { get; private set; }

	/// <summary>Gets or sets what <see cref="RunMaintenanceAsync"/> fails with; <see langword="null"/>, the default, does not fail.</summary>
	public Exception? MaintenanceFailure { get; set; }

	/// <inheritdoc/>
	public Task<bool> RunMaintenanceAsync(CancellationToken cancellationToken = default)
	{
		MaintenanceCalls++;
		return MaintenanceFailure is { } failure ? Task.FromException<bool>(failure) : Task.FromResult(MaintenanceRuns);
	}
}
