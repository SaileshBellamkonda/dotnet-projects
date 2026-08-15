// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Which changes of the hub a watch of <see cref="IWorkflowChangeFeed"/> is told about.
/// </summary>
/// <remarks>
/// The hub is the one the store is bound to, so it is not part of the filter. A change to an instance of another hub is
/// never seen, and neither is any change to another instance when one is named.
/// </remarks>
public sealed record WorkflowChangeFilter
{
	/// <summary>Gets the instance to watch, or <see langword="null"/> to watch every instance of the hub.</summary>
	/// <remarks>Compared as given, ordinally, as every instance id is.</remarks>
	public string? InstanceId { get; init; }

	/// <summary>Determines whether a watch with this filter is told about a signal.</summary>
	/// <param name="change">The signal.</param>
	/// <returns>
	/// <see langword="true"/> for <see cref="WorkflowChangeKind.ResyncRequired"/>, which a filter never hides, and for a
	/// change of the named instance, or of any instance when none is named; <see langword="false"/> otherwise.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
	public bool Matches(WorkflowChange change)
	{
		ArgumentNullException.ThrowIfNull(change);

		return change.Kind == WorkflowChangeKind.ResyncRequired
			|| InstanceId is null
			|| string.Equals(change.InstanceId, InstanceId, StringComparison.Ordinal);
	}
}
