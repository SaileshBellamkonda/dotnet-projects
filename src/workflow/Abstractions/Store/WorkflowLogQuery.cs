// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The execution whose log to read, the cursor to continue from, and the filters.
/// </summary>
/// <remarks>
/// Every filter is optional and they combine with AND.
/// </remarks>
public sealed record WorkflowLogQuery
{
	/// <summary>The page size used when a caller does not set one.</summary>
	private const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>Gets the instance whose log to read.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution whose log to read.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the sequence number to continue after, or <see langword="null"/> to start at the first entry.</summary>
	public long? AfterSequence { get; init; }

	/// <summary>Gets the task id whose step entries to include, or <see langword="null"/> for every entry.</summary>
	public int? TaskId { get; init; }

	/// <summary>Gets the least severe level to include.</summary>
	public WorkflowLogLevel MinimumLevel { get; init; }

	/// <summary>Gets the most entries to return.</summary>
	public int PageSize { get; init; } = DEFAULT_PAGE_SIZE;
}
