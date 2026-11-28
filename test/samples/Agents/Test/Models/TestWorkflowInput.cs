// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.Test.Models;

/// <summary>
/// Test workflow input model for workflow testing.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated reflectively by Workflow when deserializing a workflow's input.")]
internal sealed record TestWorkflowInput : BaseInput
{
	/// <summary>
	/// Gets or sets the start timestamp for test execution.
	/// </summary>
	/// <value>
	/// A nullable <see cref="DateTime"/> or <see langword="null"/> if not specified.
	/// </value>
	public DateTime? Start { get; set; }
}
