// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The log of one execution. An entry's sequence number is its position in <see cref="Entries"/>, from one.
/// </summary>
internal sealed class InMemoryLogStream
{
	/// <summary>Gets the entries, oldest first.</summary>
	internal List<WorkflowLogEntry> Entries { get; } = [];

	/// <summary>Gets or sets whether the execution reached its limit and takes no more.</summary>
	internal bool IsCapped { get; set; }
}
