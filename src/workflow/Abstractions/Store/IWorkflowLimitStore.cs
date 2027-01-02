// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Keeps the step limits and fairness settings of a task hub and admits the steps that wait for them.
/// </summary>
/// <remarks>
/// <para>
/// An optional facet, like <see cref="IWorkflowScheduleStore"/>: a caller asks a store for it with <c>is</c>. It is one
/// facet for limits and fairness, because a store enforces all of them or none.
/// </para>
/// <para>
/// <strong>Hub scope.</strong> Every member reads and writes the limits, settings and steps of the store's own task hub
/// only, and nothing here affects the steps of another hub. The same limit name or fairness key may exist in two hubs.
/// Deleting a hub removes its limits and settings.
/// </para>
/// <para>
/// <strong>Admission.</strong> A step is admitted when its named limit has room and its fairness key is under its running
/// cap, checked together. Until then it waits and no claim takes it. An admitted step holds its place until it leaves the
/// step queue, also when the lease on it expires or a worker abandons it for later. A store admits on its own when a step
/// is queued, completed or removed.
/// </para>
/// <para>
/// <strong>A missing limit.</strong> A step that names a limit the hub has not defined waits, and stays waiting until the
/// limit is defined: an unknown name never runs a step unlimited. <see cref="GetLimitUsageAsync"/> reports the name. A
/// fairness key without a configuration of its own takes the defaults of <see cref="WorkflowFairnessSettings"/>.
/// </para>
/// <para>
/// <strong>What a change applies to.</strong> A changed or deleted limit, weight or cap applies to every step that no
/// worker holds: waiting steps, and admitted steps not yet claimed, which are judged again. A step that a worker holds is
/// left to finish.
/// </para>
/// </remarks>
public interface IWorkflowLimitStore
{
	/// <summary>Stores a limit, adding it or replacing the one of the same name.</summary>
	/// <param name="definition">The limit; its name identifies it.</param>
	/// <param name="onlyIfAbsent">
	/// <see langword="true"/> to leave a limit of this name as it is, as a declaration in code does so that it never
	/// overwrites the value of an operator.
	/// </param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with <see langword="true"/> when the definition was written, or with <see langword="false"/> when one was kept.</returns>
	/// <remarks>
	/// The change applies to every step of the name that no worker holds, and steps that waited for the name to be defined
	/// are judged.
	/// </remarks>
	/// <exception cref="ArgumentException"><see cref="WorkflowLimitDefinition.Validate"/> refuses the definition.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<bool> SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent = false, CancellationToken cancellationToken = default);

	/// <summary>Removes the definition of a limit.</summary>
	/// <param name="name">The name of the limit.</param>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task completing with <see langword="true"/> when the limit was removed, or with <see langword="false"/> when the hub has none of this name.</returns>
	/// <remarks>
	/// The name is missing from then on: its steps that no worker holds wait until it is defined again. Nothing is removed
	/// from the step queue.
	/// </remarks>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<bool> DeleteLimitAsync(string name, CancellationToken cancellationToken = default);

	/// <summary>Lists the limits the hub defines, ordered by name.</summary>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the definitions, empty when the hub has none.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyList<WorkflowLimitDefinition>> ListLimitsAsync(CancellationToken cancellationToken = default);

	/// <summary>Reads how many steps run and wait under each key of each limit.</summary>
	/// <param name="name">The limit to read, or <see langword="null"/> for every name.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with one entry for each name and key that has a step in the queue, whether the name is defined or
	/// not. A limit without steps has no entry.
	/// </returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyList<WorkflowLimitUsage>> GetLimitUsageAsync(string? name = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the fairness settings of the hub.</summary>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the settings, which are the defaults of the record when none were ever stored.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowFairnessSettings> GetFairnessSettingsAsync(CancellationToken cancellationToken = default);

	/// <summary>Stores the fairness settings of the hub.</summary>
	/// <param name="settings">The settings, which replace all of the stored ones.</param>
	/// <param name="onlyIfAbsent"><see langword="true"/> to keep settings that were stored before, as a declaration in code does.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with <see langword="true"/> when the settings were written, or with <see langword="false"/> when stored ones were kept.</returns>
	/// <remarks>
	/// Changed caps and weights apply to every step that no worker holds. Switching weighted order off leaves the queued
	/// steps as they are; switching it on covers the steps already queued, at the latest with the next
	/// <see cref="AdmitWaitingStepsAsync"/>. Caps act either way.
	/// </remarks>
	/// <exception cref="ArgumentException"><see cref="WorkflowFairnessSettings.Validate"/> refuses the settings.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<bool> SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent = false, CancellationToken cancellationToken = default);

	/// <summary>Reads the configuration of one fairness key.</summary>
	/// <param name="key">The fairness key; the empty string is the work that has none.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the configuration, or with <see langword="null"/> when the key has none.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowFairnessKey?> GetFairnessKeyAsync(string key, CancellationToken cancellationToken = default);

	/// <summary>Stores the weight and cap of one fairness key.</summary>
	/// <param name="configuration">The configuration, which replaces the one of the same key.</param>
	/// <param name="onlyIfAbsent"><see langword="true"/> to leave a configured key as it is, as a declaration in code does.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with <see langword="true"/> when the configuration was written, or with <see langword="false"/> when one was kept.</returns>
	/// <remarks>A changed weight or cap applies to every step of the key that no worker holds.</remarks>
	/// <exception cref="ArgumentException"><see cref="WorkflowFairnessKey.Validate"/> refuses the configuration.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<bool> SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent = false, CancellationToken cancellationToken = default);

	/// <summary>Removes the configuration of one fairness key, which takes the defaults of the hub from then on.</summary>
	/// <param name="key">The fairness key.</param>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task completing with <see langword="true"/> when a configuration was removed, or with <see langword="false"/> when the key had none.</returns>
	/// <remarks>The change applies to every step of the key that no worker holds.</remarks>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<bool> DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken = default);

	/// <summary>Reads how many steps run and wait under the fairness keys with the most waiting steps.</summary>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with at most <see cref="WorkflowLimitConstants.MAX_FAIRNESS_USAGE_KEYS"/> entries, the keys with
	/// the most waiting steps first.
	/// </returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyList<WorkflowFairnessUsage>> GetFairnessUsageAsync(CancellationToken cancellationToken = default);

	/// <summary>Admits the waiting steps that have room now and tags the queued steps that weighted order needs tagged.</summary>
	/// <param name="cancellationToken">A token to observe while admitting.</param>
	/// <returns>A task completing with the number of steps admitted by the call.</returns>
	/// <remarks>
	/// A backstop for an admission that was missed, called every <see cref="WorkflowLimitConstants.BackstopInterval"/>. It
	/// is safe to call from several callers at once, and returns at once on a hub with no limit, cap or fairness.
	/// </remarks>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<int> AdmitWaitingStepsAsync(CancellationToken cancellationToken = default);
}
