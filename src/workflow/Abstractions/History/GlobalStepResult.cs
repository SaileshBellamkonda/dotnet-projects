// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>The result of one global step call, kept on the record of the turn that computed it.</summary>
/// <remarks>
/// A global step is computed by the engine inside the workflow turn, so it has no scheduled or completed record of its
/// own. A replay that reaches the same task id with the same <see cref="Step"/> and <see cref="Name"/> returns
/// <see cref="Result"/> instead of computing it again. The input of the call is not kept, nor any digest of it.
/// </remarks>
public sealed record GlobalStepResult
{
	/// <summary>Gets the task id the call took.</summary>
	/// <value>The position of the call among everything the workflow asked for that takes a task id.</value>
	public required int TaskId { get; init; }

	/// <summary>Gets the name of the global step.</summary>
	/// <value>The reserved step name the call was made under, such as <c>$global/Hash</c>.</value>
	public required string Step { get; init; }

	/// <summary>Gets the name the workflow gave the call.</summary>
	/// <value>The name that tells the call apart from others of the same global step.</value>
	public required string Name { get; init; }

	/// <summary>Gets the computed value.</summary>
	/// <value>The text the call returned, as the engine computed it.</value>
	public required string Result { get; init; }
}
