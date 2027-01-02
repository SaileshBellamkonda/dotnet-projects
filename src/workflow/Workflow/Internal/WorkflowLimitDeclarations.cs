// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// The limits and fairness configuration a host declares for one worker, stored when the worker starts.
/// </summary>
internal sealed class WorkflowLimitDeclarations
{
	private readonly Dictionary<string, WorkflowLimitDefinition> _limits = new(StringComparer.Ordinal);

	private readonly Dictionary<string, WorkflowFairnessKey> _keys = new(StringComparer.Ordinal);

	private WorkflowFairnessSettings? _settings;

	/// <summary>Adds a limit, replacing an earlier declaration of the same name.</summary>
	/// <param name="definition">The limit.</param>
	/// <exception cref="ArgumentException"><see cref="WorkflowLimitDefinition.Validate"/> refuses it.</exception>
	public void Add(WorkflowLimitDefinition definition)
	{
		ArgumentNullException.ThrowIfNull(definition);
		definition.Validate();
		_limits[definition.Name] = definition;
	}

	/// <summary>Adds the fairness settings and keys, each replacing an earlier declaration.</summary>
	/// <param name="settings">The settings of the hub.</param>
	/// <param name="keys">The configurations of single keys.</param>
	/// <exception cref="ArgumentException">A value is invalid; nothing is added then.</exception>
	public void Add(WorkflowFairnessSettings settings, IReadOnlyList<WorkflowFairnessKey> keys)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(keys);
		settings.Validate();
		foreach (WorkflowFairnessKey key in keys)
		{
			ArgumentNullException.ThrowIfNull(key, nameof(keys));
			key.Validate();
		}

		_settings = settings;
		foreach (WorkflowFairnessKey key in keys)
		{
			_keys[key.Key] = key;
		}
	}

	/// <summary>Stores what was declared and is not stored yet; a stored value is never replaced.</summary>
	/// <param name="store">The store of the worker.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task that completes once every declaration is stored.</returns>
	/// <exception cref="WorkflowStoreConfigurationException">Something was declared and the store does not implement <see cref="IWorkflowLimitStore"/>.</exception>
	public async Task ApplyAsync(IWorkflowStore store, CancellationToken cancellationToken)
	{
		if (_limits.Count == 0 && _settings is null)
		{
			return;
		}

		if (store is not IWorkflowLimitStore limits)
		{
			throw new WorkflowStoreConfigurationException(
				$"Limits or fairness are declared, but the workflow store '{store.GetType().Name}' enforces none: it does not implement {nameof(IWorkflowLimitStore)}.");
		}

		// Caps come first, so that a limit that releases waiting steps already finds them.
		if (_settings is { } settings)
		{
			_ = await limits.SetFairnessSettingsAsync(settings, onlyIfAbsent: true, cancellationToken).ConfigureAwait(false);
		}

		foreach (WorkflowFairnessKey key in _keys.Values)
		{
			_ = await limits.SetFairnessKeyAsync(key, onlyIfAbsent: true, cancellationToken).ConfigureAwait(false);
		}

		foreach (WorkflowLimitDefinition definition in _limits.Values)
		{
			_ = await limits.SetLimitAsync(definition, onlyIfAbsent: true, cancellationToken).ConfigureAwait(false);
		}
	}
}
