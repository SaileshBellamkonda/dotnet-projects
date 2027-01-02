// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

// The registrations of step prefixes and catalogue sources.
public sealed partial class WorkflowWorkerBuilder
{
	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStepPrefix(string prefix, Func<IServiceProvider, string?, StepDefinition> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);

		// Refused here, at the registration, so the failure names the caller's own line.
		WorkflowWorker.ThrowIfReservedStepPrefix(prefix, nameof(prefix));
		if (_stepPrefixes.Exists(registered => string.Equals(registered.Prefix, prefix, StringComparison.Ordinal)))
		{
			throw new InvalidOperationException($"The step prefix '{prefix}' is already registered.");
		}

		_stepPrefixes.Add((prefix, factory));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStepCatalogSource(Func<IServiceProvider, string?, IWorkflowStepCatalogSource> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);
		_stepCatalogSources.Add(factory);
		return this;
	}

	/// <summary>Turns a catalogue source registration into a read of the source, resolved in a scope of its own each time.</summary>
	private static Func<CancellationToken, Task<IReadOnlyList<WorkflowStepDescriptor>>> ReadInOwnScope(
		IServiceScopeFactory scopes, Func<IServiceProvider, string?, IWorkflowStepCatalogSource> factory, string? serviceKey)
		=> async cancellationToken =>
		{
			AsyncServiceScope scope = scopes.CreateAsyncScope();
			await using (scope.ConfigureAwait(false))
			{
				return await factory(scope.ServiceProvider, serviceKey).ListStepsAsync(cancellationToken).ConfigureAwait(false);
			}
		};
}
