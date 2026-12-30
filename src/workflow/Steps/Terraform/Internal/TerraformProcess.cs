// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.Processes;

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <summary>What runs the program; the tests replace it.</summary>
internal sealed class TerraformProcess
{
	/// <summary>Gets or sets what runs a program.</summary>
	internal Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> RunProgram { get; set; } = ProcessRunner.RunAsync;
}
