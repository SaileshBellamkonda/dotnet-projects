// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>Lists steps a worker publishes to the worker registry besides those registered with its builder.</summary>
/// <remarks>
/// <para>
/// A source describes steps that exist only while the worker runs, such as those a
/// <see cref="IWorkflowWorkerBuilder.AddStepPrefix"/> registration answers. It changes only what is listed: what a
/// worker can run is decided by its registrations.
/// </para>
/// <para>
/// The worker reads every source before it registers itself and again at each heartbeat, and registers again when the
/// listed steps changed, so a change shows within one heartbeat interval. A source that throws, or takes longer than a
/// heartbeat interval, keeps the list it last returned. A source is read only by a worker that publishes itself to the
/// worker registry.
/// </para>
/// </remarks>
public interface IWorkflowStepCatalogSource
{
	/// <summary>Lists the steps this source publishes now.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the steps, in any order.</returns>
	Task<IReadOnlyList<WorkflowStepDescriptor>> ListStepsAsync(CancellationToken cancellationToken = default);
}
