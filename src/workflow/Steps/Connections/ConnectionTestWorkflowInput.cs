// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>The input of the workflow that tests a connection.</summary>
public sealed record ConnectionTestWorkflowInput : BaseInput
{
	/// <summary>Gets the name of the connection to test.</summary>
	[ConnectionName]
	public required string ConnectionName { get; init; }
}
