// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The time range, interval and filters of a workflow trend.
/// </summary>
/// <remarks>
/// The range includes <see cref="TimeFrom"/> and excludes <see cref="TimeTo"/>, so adjacent ranges never count a
/// workflow twice. Intervals are aligned on <see cref="TimeFrom"/>.
/// </remarks>
public sealed record WorkflowTrendQuery
{
	/// <summary>Gets the start of the range, inclusive, and the start of the first interval.</summary>
	public required DateTime TimeFrom { get; init; }

	/// <summary>Gets the end of the range, exclusive.</summary>
	public required DateTime TimeTo { get; init; }

	/// <summary>Gets the length of each interval. Must be positive.</summary>
	public required TimeSpan Bucket { get; init; }

	/// <summary>Gets the prefix a workflow name must start with.</summary>
	public string? NamePrefix { get; init; }

	/// <summary>Gets tag values every counted instance must carry, matched exactly and combined with AND.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets a value indicating whether hidden instances are counted too.</summary>
	/// <remarks>
	/// Hidden instances are left out of lists, counts, trends and recent runs unless this, or its counterpart on the read,
	/// is set. A read of one instance by its id and a read of an instance's children return them regardless.
	/// </remarks>
	public bool IncludeHidden { get; init; }

	/// <summary>Gets the name patterns the counted workflows are limited to, or <see langword="null"/> for no restriction.</summary>
	/// <remarks>
	/// The patterns are read as <see cref="WorkflowNamePatterns"/> describes, and an empty list selects nothing.
	/// Only the server sets this, from what the caller may see. It is not part of the JSON form, so a request body cannot.
	/// A store applies it only if it implements <see cref="IWorkflowNameFilteringStore"/>.
	/// </remarks>
	[JsonIgnore]
	public IReadOnlyList<string>? AllowedNamePatterns { get; init; }
}
