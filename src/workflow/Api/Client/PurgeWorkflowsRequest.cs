// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Selects the instances a bulk purge deletes. Deletion is unrecoverable.</summary>
/// <remarks>
/// The predicates narrow one another: an instance is purged only when it matches all of the ones given. The API
/// refuses a request whose <see cref="RuntimeStatus"/> is empty or names a status that is not terminal, or whose
/// <see cref="InstanceIds"/> is empty.
/// </remarks>
public sealed record PurgeWorkflowsRequest
{
	/// <summary>Gets the earliest creation time to purge, inclusive.</summary>
	public required DateTimeOffset CreatedTimeFrom { get; init; }

	/// <summary>Gets the latest creation time to purge, inclusive, or <see langword="null"/> for no upper bound.</summary>
	public DateTimeOffset? CreatedTimeTo { get; init; }

	/// <summary>Gets the latest completion time to purge, inclusive, or <see langword="null"/> for no bound.</summary>
	/// <remarks>Set it to purge by how long ago an instance finished; the creation times say only how old it is.</remarks>
	public DateTimeOffset? CompletedTimeTo { get; init; }

	/// <summary>Gets the statuses to purge, by published name: <c>Completed</c>, <c>Failed</c>, <c>Canceled</c> or <c>Terminated</c>.</summary>
	public required IReadOnlyList<string> RuntimeStatus { get; init; }

	/// <summary>Gets the instances to purge, or <see langword="null"/> to purge by the other predicates alone.</summary>
	public IReadOnlyList<string>? InstanceIds { get; init; }

	/// <summary>Gets the most instances to delete in this call, or <see langword="null"/> for no cap.</summary>
	/// <remarks>To drain a larger set, repeat until fewer than this many were deleted.</remarks>
	public int? Limit { get; init; }
}
