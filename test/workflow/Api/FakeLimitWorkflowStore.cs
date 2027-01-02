// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that keeps limits and fairness settings too, in memory, and records what it was asked
/// to change. It admits nothing.
/// </summary>
internal sealed class FakeLimitWorkflowStore : FakeWorkflowStore, IWorkflowLimitStore
{
	private readonly SortedDictionary<string, WorkflowLimitDefinition> _limits = new(StringComparer.Ordinal);
	private readonly SortedDictionary<string, WorkflowFairnessKey> _keys = new(StringComparer.Ordinal);

	/// <summary>Gets the limits as they are stored now, by name.</summary>
	public IReadOnlyDictionary<string, WorkflowLimitDefinition> Limits => _limits;

	/// <summary>Gets the configured fairness keys, by key.</summary>
	public IReadOnlyDictionary<string, WorkflowFairnessKey> Keys => _keys;

	/// <summary>Gets the fairness settings as they are stored now.</summary>
	public WorkflowFairnessSettings Settings { get; private set; } = new();

	/// <summary>Gets the usage every limit read answers with, instead of one idle entry for each limit.</summary>
	public IReadOnlyList<WorkflowLimitUsage>? LimitUsage { get; init; }

	/// <summary>Gets the usage the fairness read answers with, instead of one idle entry for each key.</summary>
	public IReadOnlyList<WorkflowFairnessUsage>? FairnessUsage { get; init; }

	/// <summary>Gets the names of the members that were called, in order.</summary>
	public List<string> Calls { get; } = [];

	/// <summary>Creates a store that holds the limit <c>mail</c> and the fairness key <c>tenant-a</c>, with no call recorded.</summary>
	/// <returns>The seeded store.</returns>
	public static FakeLimitWorkflowStore Seeded()
	{
		FakeLimitWorkflowStore store = new();
		store._limits["mail"] = new WorkflowLimitDefinition { Name = "mail", MaxConcurrent = 1 };
		store._keys["tenant-a"] = new WorkflowFairnessKey { Key = "tenant-a", Weight = 2 };
		return store;
	}

	/// <inheritdoc/>
	public Task<bool> SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);
		Calls.Add(nameof(SetLimitAsync));
		if (onlyIfAbsent && _limits.ContainsKey(definition.Name))
		{
			return Task.FromResult(false);
		}

		_limits[definition.Name] = definition;
		return Task.FromResult(true);
	}

	/// <inheritdoc/>
	public Task<bool> DeleteLimitAsync(string name, CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(DeleteLimitAsync));
		return Task.FromResult(_limits.Remove(name));
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowLimitDefinition>> ListLimitsAsync(CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(ListLimitsAsync));
		return Task.FromResult<IReadOnlyList<WorkflowLimitDefinition>>([.. _limits.Values]);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowLimitUsage>> GetLimitUsageAsync(string? name = null, CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(GetLimitUsageAsync));
		return Task.FromResult<IReadOnlyList<WorkflowLimitUsage>>(LimitUsage ??
		[
			.. _limits.Keys
				.Where(limit => name is null || string.Equals(limit, name, StringComparison.Ordinal))
				.Select(static limit => new WorkflowLimitUsage { Name = limit, IsDefined = true }),
		]);
	}

	/// <inheritdoc/>
	public Task<WorkflowFairnessSettings> GetFairnessSettingsAsync(CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(GetFairnessSettingsAsync));
		return Task.FromResult(Settings);
	}

	/// <inheritdoc/>
	public Task<bool> SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(SetFairnessSettingsAsync));
		Settings = settings;
		return Task.FromResult(true);
	}

	/// <inheritdoc/>
	public Task<WorkflowFairnessKey?> GetFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(GetFairnessKeyAsync));
		return Task.FromResult(_keys.GetValueOrDefault(key));
	}

	/// <inheritdoc/>
	public Task<bool> SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		Calls.Add(nameof(SetFairnessKeyAsync));
		if (onlyIfAbsent && _keys.ContainsKey(configuration.Key))
		{
			return Task.FromResult(false);
		}

		_keys[configuration.Key] = configuration;
		return Task.FromResult(true);
	}

	/// <inheritdoc/>
	public Task<bool> DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(DeleteFairnessKeyAsync));
		return Task.FromResult(_keys.Remove(key));
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowFairnessUsage>> GetFairnessUsageAsync(CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(GetFairnessUsageAsync));
		return Task.FromResult<IReadOnlyList<WorkflowFairnessUsage>>(FairnessUsage ?? [.. _keys.Values.Select(static key => new WorkflowFairnessUsage { Key = key.Key, Weight = key.Weight ?? 1 })]);
	}

	/// <inheritdoc/>
	public Task<int> AdmitWaitingStepsAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}
