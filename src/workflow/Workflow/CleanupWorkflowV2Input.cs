// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Represents the input configuration for the CleanupWorkflowV2 process that manages automatic workflow instance cleanup with configurable scheduling and retention policies.
/// </summary>
/// <remarks>
/// <para>
/// This record provides configuration parameters for the cleanup workflow including retention thresholds, scheduling frequency,
/// batch processing limits, and cursor-based pagination support. It enables fine-tuned control over how workflow instances
/// are identified, selected, and removed from the Workflow storage backend.
/// </para>
/// <para>
/// The cleanup workflow uses these settings to efficiently manage storage resources by removing old or completed workflow
/// instances while maintaining system performance through batching and throttling.
/// </para>
/// </remarks>
/// <seealso cref="BaseInput"/>
public record CleanupWorkflowV2Input : BaseInput
{
	/// <summary>
	/// Gets or sets the cursor position for incremental cleanup processing and pagination.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the timestamp of the last processed workflow instance, or <see langword="null"/> to start processing from the beginning.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property enables cursor-based pagination for efficient incremental cleanup processing. The cleanup workflow uses
	/// this cursor to track progress across multiple execution cycles, preventing duplicate processing and ensuring all eligible
	/// instances are eventually processed.
	/// </para>
	/// <para>
	/// When <see langword="null"/>, the cleanup process starts from the earliest available workflow instance. When set,
	/// processing resumes from instances created after the cursor timestamp.
	/// </para>
	/// </remarks>
	public DateTime? Cursor { get; set; }

	/// <summary>
	/// Gets or sets the maximum age threshold for workflow instances to be eligible for cleanup.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> in ISO 8601 duration format specifying the age threshold. Defaults to "P7D" (7 days).
	/// </value>
	/// <remarks>
	/// <para>
	/// Workflow instances with a created or last updated timestamp older than this threshold are considered eligible for cleanup.
	/// This prevents accidental deletion of recent or active workflows and ensures sufficient retention for audit and debugging purposes.
	/// </para>
	/// <para>
	/// Example values: "P7D" (7 days), "P30D" (30 days), "PT12H" (12 hours), "P1M" (1 month).
	/// </para>
	/// </remarks>
	public string MaxAge { get; set; } = "P7D";

	/// <summary>
	/// Gets or sets the frequency interval for executing recurring cleanup operations.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> in ISO 8601 duration format specifying the cleanup execution interval. Defaults to "PT30M" (30 minutes).
	/// </value>
	/// <remarks>
	/// <para>
	/// This property determines how frequently the cleanup workflow executes. The workflow uses Workflow's timer functionality
	/// to schedule the next cleanup cycle after completing the current one, creating a continuous cleanup loop.
	/// </para>
	/// <para>
	/// Shorter intervals provide more responsive cleanup but may increase system load. Longer intervals reduce load but may allow
	/// storage to grow between cleanup cycles. Example values: "PT30M" (30 minutes), "PT1H" (1 hour), "PT4H" (4 hours).
	/// </para>
	/// </remarks>
	public string Frequency { get; set; } = "PT30M";

	/// <summary>
	/// Gets or sets the maximum number of workflow instances to process in a single cleanup batch.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> value representing the maximum batch size for cleanup operations. Defaults to 50.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property controls the batch size for cleanup operations to prevent resource exhaustion and maintain system responsiveness.
	/// Each cleanup cycle processes at most this many workflow instances before completing and potentially scheduling the next cycle.
	/// </para>
	/// <para>
	/// Larger batch sizes improve cleanup throughput but may impact system performance. Smaller batch sizes are gentler on system
	/// resources but require more cleanup cycles to process all eligible instances. Typical values range from 50 to 500 depending
	/// on system capacity and storage backend performance.
	/// </para>
	/// </remarks>
	public int Limit { get; set; } = 50;
}
