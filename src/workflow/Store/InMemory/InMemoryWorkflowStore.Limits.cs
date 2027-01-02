// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Step limits, fairness and the admission of waiting steps.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowLimitStore
{
	/// <inheritdoc />
	public bool SupportsStepLimits => true;

	/// <inheritdoc />
	public async Task<bool> SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);
		definition.Validate();

		return await ExecuteAsync((hub, now) =>
		{
			if (onlyIfAbsent && hub.Limits.ContainsKey(definition.Name))
			{
				return false;
			}

			hub.Limits[definition.Name] = definition;
			JudgeAgain(hub, now);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<bool> DeleteLimitAsync(string name, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return await ExecuteAsync((hub, now) =>
		{
			if (!hub.Limits.Remove(name))
			{
				return false;
			}

			JudgeAgain(hub, now);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowLimitDefinition>> ListLimitsAsync(CancellationToken cancellationToken = default)
		=> ExecuteAsync<IReadOnlyList<WorkflowLimitDefinition>>(
			static (hub, _) => [.. hub.Limits.Values.OrderBy(definition => definition.Name, StringComparer.Ordinal)],
			cancellationToken);

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowLimitUsage>> GetLimitUsageAsync(string? name = null, CancellationToken cancellationToken = default)
		=> ExecuteAsync<IReadOnlyList<WorkflowLimitUsage>>((hub, _) =>
			[.. hub.StepMessages.Values
				.Where(step => step.LimitName is not null && (name is null || step.LimitName == name))
				// Not null: the filter above keeps limited steps only.
				.GroupBy(step => (Name: step.LimitName!, Key: step.LimitKey))
				.OrderBy(group => group.Key.Name, StringComparer.Ordinal)
				.ThenBy(group => group.Key.Key, StringComparer.Ordinal)
				.Select(group => new WorkflowLimitUsage
				{
					Name = group.Key.Name,
					Key = group.Key.Key,
					IsDefined = hub.Limits.ContainsKey(group.Key.Name),
					Running = group.Count(step => !step.IsWaiting),
					Waiting = group.Count(step => step.IsWaiting),
					OldestWaitingAt = OldestWaitingAt(group),
				})], cancellationToken);

	/// <inheritdoc />
	public Task<WorkflowFairnessSettings> GetFairnessSettingsAsync(CancellationToken cancellationToken = default)
		=> ExecuteAsync(static (hub, _) => hub.FairnessSettings ?? new WorkflowFairnessSettings(), cancellationToken);

	/// <inheritdoc />
	public async Task<bool> SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(settings);
		settings.Validate();

		return await ExecuteAsync((hub, now) =>
		{
			if (onlyIfAbsent && hub.FairnessSettings is not null)
			{
				return false;
			}

			hub.FairnessSettings = settings;
			JudgeAgain(hub, now);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<WorkflowFairnessKey?> GetFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);

		return await ExecuteAsync((hub, _) => hub.FairnessKeys.GetValueOrDefault(key), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<bool> SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		configuration.Validate();

		return await ExecuteAsync((hub, now) =>
		{
			if (onlyIfAbsent && hub.FairnessKeys.ContainsKey(configuration.Key))
			{
				return false;
			}

			hub.FairnessKeys[configuration.Key] = configuration;
			JudgeAgain(hub, now);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<bool> DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);

		return await ExecuteAsync((hub, now) =>
		{
			if (!hub.FairnessKeys.Remove(key))
			{
				return false;
			}

			JudgeAgain(hub, now);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowFairnessUsage>> GetFairnessUsageAsync(CancellationToken cancellationToken = default)
		=> ExecuteAsync<IReadOnlyList<WorkflowFairnessUsage>>(static (hub, _) =>
			[.. hub.StepMessages.Values
				.GroupBy(step => step.FairnessKey, StringComparer.Ordinal)
				.Select(group => new WorkflowFairnessUsage
				{
					Key = group.Key,
					Weight = WeightOf(hub, group.Key),
					MaxRunning = RunningCapOf(hub, group.Key),
					Running = group.Count(step => !step.IsWaiting),
					Waiting = group.Count(step => step.IsWaiting),
					OldestWaitingAt = OldestWaitingAt(group),
				})
				.OrderByDescending(usage => usage.Waiting)
				.ThenBy(usage => usage.Key, StringComparer.Ordinal)
				.Take(WorkflowLimitConstants.MAX_FAIRNESS_USAGE_KEYS)], cancellationToken);

	/// <inheritdoc />
	public Task<int> AdmitWaitingStepsAsync(CancellationToken cancellationToken = default)
		=> ExecuteAsync(AdmitWaiting, cancellationToken);

	private static DateTime? OldestWaitingAt(IEnumerable<InMemoryStepMessage> steps)
		=> steps.Where(step => step.IsWaiting).Min(step => (DateTime?)step.QueuedAt);

	/// <summary>Gets the most steps of a fairness key that may be admitted at once, or <see langword="null"/>.</summary>
	/// <remarks>The default of the hub leaves the work without a key alone.</remarks>
	private static int? RunningCapOf(InMemoryHub hub, string fairnessKey)
		=> hub.FairnessKeys.GetValueOrDefault(fairnessKey)?.MaxRunning
			?? (fairnessKey.Length == 0 ? null : hub.FairnessSettings?.DefaultMaxRunning);

	/// <summary>
	/// Applies changed limits, caps or weights: every admitted step that no lease is on waits again and is judged with
	/// the rest. A leased step keeps its place, also when its lease expired or it was given up for later. The steps that
	/// no lease is on are tagged anew, so that a tag taken from another queue's clock does not move with them.
	/// </summary>
	private void JudgeAgain(InMemoryHub hub, DateTime now)
	{
		ReleaseReservedStarts(hub, now);
		foreach (InMemoryStepMessage step in hub.StepMessages.Values.Where(step => step.LockToken is null))
		{
			step.VisibleAt = InMemoryStepMessage.WAITING;
			step.FairTag = null;
			step.AdmissionTag = null;
			step.IsFairReady = false;
		}

		AdmitWaiting(hub, now);
	}

	/// <summary>
	/// Admits every waiting step that has room in its limit, its rate and the cap of its key, the higher level first. Within
	/// a level the older step comes first, or the smaller tag in weighted order. Every operation that queues, removes or
	/// releases a step ends here, so no step that could run is left waiting and a newer one never passes it. In weighted
	/// order the steps are tagged here as well. The caller holds the lock of the database.
	/// </summary>
	/// <returns>The number of steps admitted.</returns>
	private int AdmitWaiting(InMemoryHub hub, DateTime now)
	{
		// Every waiting step is judged below, which notes again the rates that are still waited for.
		foreach (InMemoryRate rate in hub.Rates.Values)
		{
			rate.WakeAt = null;
		}

		bool isWeighted = IsWeighted(hub);
		if (isWeighted)
		{
			TagSteps(hub, now);
			RemoveIdleClocks(hub);
		}

		InMemoryStepMessage[] waiting = [.. hub.StepMessages.Values
			.Where(step => step.IsWaiting)
			.OrderBy(step => step.Priority)
			.ThenBy(step => step.Sequence)];
		if (waiting.Length == 0)
		{
			return 0;
		}

		Dictionary<(string? Name, string? Key), int> underLimit = [];
		Dictionary<string, int> underKey = new(StringComparer.Ordinal);
		foreach (InMemoryStepMessage step in hub.StepMessages.Values.Where(step => !step.IsWaiting))
		{
			Count(step);
		}

		int admitted = 0;
		foreach (InMemoryStepMessage step in isWeighted ? InWeightedOrder(hub, waiting, HasRoom) : waiting)
		{
			// A name the hub does not define keeps its steps waiting.
			WorkflowLimitDefinition? definition = null;
			if (step.LimitName is not null
				&& (!hub.Limits.TryGetValue(step.LimitName, out definition)
					|| underLimit.GetValueOrDefault((step.LimitName, step.LimitKey)) >= definition.MaxConcurrent))
			{
				continue;
			}

			if (underKey.GetValueOrDefault(step.FairnessKey) >= RunningCapOf(hub, step.FairnessKey))
			{
				continue;
			}

			// Last, so that a step blocked for another reason takes no token.
			if (definition is not null && !TryReserveStart(hub, step, definition, now))
			{
				continue;
			}

			// The time it was first due, so that admitted steps are claimed in the order they arrived in, unless its rate
			// lets it start only later.
			step.VisibleAt = step.RateStartAt > step.AvailableAt ? step.RateStartAt.Value : step.AvailableAt;
			Count(step);
			admitted++;
		}

		RemoveIdleRates(hub, now);
		if (isWeighted)
		{
			EnterReadySet(hub, now);
		}

		if (admitted > 0)
		{
			_database.GetWorkSignal(HubName).Raise(WorkflowWorkItemKind.Workflow);
		}

		return admitted;

		void Count(InMemoryStepMessage step)
		{
			underLimit[(step.LimitName, step.LimitKey)] = underLimit.GetValueOrDefault((step.LimitName, step.LimitKey)) + 1;
			underKey[step.FairnessKey] = underKey.GetValueOrDefault(step.FairnessKey) + 1;
		}

		bool HasRoom(InMemoryStepMessage step)
			=> (step.LimitName is null
					|| (hub.Limits.TryGetValue(step.LimitName, out WorkflowLimitDefinition? limit)
						&& !(underLimit.GetValueOrDefault((step.LimitName, step.LimitKey)) >= limit.MaxConcurrent)))
				&& !(underKey.GetValueOrDefault(step.FairnessKey) >= RunningCapOf(hub, step.FairnessKey));
	}
}
