// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>What a short look at a <see cref="RunGraphNode"/> shows of its input and output.</summary>
public sealed record RunGraphNodePreview
{
	/// <summary>Gets the input, or <see langword="null"/> when none is known.</summary>
	public RunGraphPayloadSummary? Input { get; init; }

	/// <summary>Gets the output, or <see langword="null"/> when none is known.</summary>
	public RunGraphPayloadSummary? Output { get; init; }
}
