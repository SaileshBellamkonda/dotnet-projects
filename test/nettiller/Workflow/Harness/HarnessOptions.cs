// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Harness;

/// <summary>
/// Options for <see cref="NetTillerWorkflowHarness"/>.
/// </summary>
internal sealed class HarnessOptions
{
	/// <summary>Gets the credential domains (service keys) to register fake steps for, besides the default one.</summary>
	public List<string> Domains { get; } = [];

	/// <summary>Gets or sets the workflow types to register instead of every NetTiller workflow.</summary>
	public Type[]? WorkflowTypes { get; set; }

	/// <summary>Gets or sets how many turns one execution generation may take before the harness gives up.</summary>
	/// <remarks>
	/// A turn budget, not a wall-clock one: nothing here runs on real time (timers jump the harness's virtual
	/// clock straight to their fire instant), so a stuck workflow is a logic bug — an unbounded retry loop, most
	/// commonly — rather than something a longer timeout would ever resolve.
	/// </remarks>
	public int MaxTurnsPerGeneration { get; set; } = 1_000;
}
