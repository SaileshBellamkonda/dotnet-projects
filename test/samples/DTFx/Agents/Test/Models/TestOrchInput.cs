// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.DTFx.Test.Models;

/// <summary>
/// Test orchestration input model for DTFx workflow testing.
/// </summary>
internal sealed record TestOrchInput : BaseInput
{
	/// <summary>
	/// Gets or sets the start timestamp for test execution.
	/// </summary>
	/// <value>
	/// A nullable <see cref="DateTime"/> or <see langword="null"/> if not specified.
	/// </value>
	public DateTime? Start { get; set; }
}
