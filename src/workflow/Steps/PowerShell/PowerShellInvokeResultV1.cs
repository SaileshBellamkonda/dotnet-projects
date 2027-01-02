// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>The result of <c>PowerShell/Invoke</c>.</summary>
/// <param name="Output">What the script returned and wrote to the host, formatted as text. Empty when the request omits output.</param>
/// <param name="Errors">The errors of the script, one for each line. Empty when the request omits output.</param>
/// <param name="ExitCode">The code the script or its last native program ended with; <c>1</c> after a terminating error.</param>
/// <param name="Truncated">Whether output or errors were cut at <see cref="PowerShellStepOptions.MaxOutputLength"/>.</param>
/// <remarks>The secrets the step knows are replaced in both texts. A secret that a script transforms is not found.</remarks>
public sealed record PowerShellInvokeResultV1(string Output, string Errors, int ExitCode, bool Truncated) : BaseResult;
