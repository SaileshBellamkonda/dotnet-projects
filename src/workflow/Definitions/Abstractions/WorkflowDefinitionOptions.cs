// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>What the definitions of a host may use.</summary>
/// <remarks>The allow lists hold name patterns, as <see cref="WorkflowNamePatterns"/> reads them. An empty list admits nothing.</remarks>
public sealed class WorkflowDefinitionOptions
{
	/// <summary>Gets the patterns of the steps a definition may call.</summary>
	/// <value>The patterns, empty by default.</value>
	public IList<string> AllowedSteps { get; } = [];

	/// <summary>Gets the patterns of the code workflows a definition may call.</summary>
	/// <value>The patterns, empty by default.</value>
	public IList<string> AllowedWorkflows { get; } = [];

	/// <summary>Gets the patterns of the connections a definition may use.</summary>
	/// <value>The patterns, empty by default.</value>
	public IList<string> AllowedConnections { get; } = [];

	/// <summary>Gets the limit and priority of steps. The first entry that matches a step name applies.</summary>
	/// <value>The entries in order, empty by default.</value>
	public IList<DefinitionStepLimit> StepLimits { get; } = [];
}
