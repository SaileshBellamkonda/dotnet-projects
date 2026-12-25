// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>The result of the workflow that tests a connection.</summary>
public sealed record ConnectionTestWorkflowResult : BaseResult
{
	/// <summary>Gets the outcome of the test.</summary>
	public required ConnectionTestResult Test { get; init; }
}
