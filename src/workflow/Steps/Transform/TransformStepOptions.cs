// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The options of the Transform steps, named by the service key of <c>AddTransformSteps</c>.</summary>
public sealed class TransformStepOptions
{
	/// <summary>Gets the folders that source files may be read from and results written to.</summary>
	/// <value>Absolute paths. With none, every local path is refused.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>Gets or sets the largest source that a step reads, also the input of <c>Map</c> and the template and data of <c>Template</c>.</summary>
	/// <value>
	/// UTF-8 bytes, 1,048,576 by default. A larger source fails the step. So does a CSV table whose names and values come to more than eight times
	/// this, as each row of a table with a header repeats the column names.
	/// </value>
	public int MaxInputBytes { get; set; } = 1_048_576;

	/// <summary>Gets or sets the largest result that a step returns or writes.</summary>
	/// <value>UTF-8 bytes, 262,144 by default. A larger result fails the step and nothing is written.</value>
	public int MaxOutputBytes { get; set; } = 262_144;
}
