// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Tuning for one <see cref="WorkflowRunContext.CreateSubWorkflow{TResult}(string, string?, string?, object?, SubWorkflowOptions)"/> call.
/// </summary>
/// <remarks>
/// An options object with nothing set asks for the same sub-workflow as a call that takes no options.
/// </remarks>
public sealed class SubWorkflowOptions
{
	/// <summary>Gets a value indicating whether the sub-workflow instance is created hidden.</summary>
	/// <value><see langword="true"/> to create the instance hidden; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances,
	/// and is always returned by its id and among the children of its parent. Replay does not compare this value with
	/// what history recorded: a sub-workflow already created stays as it was created.
	/// </remarks>
	public bool IsHidden { get; init; } = true;
}
