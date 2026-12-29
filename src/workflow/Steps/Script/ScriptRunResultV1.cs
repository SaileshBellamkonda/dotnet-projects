// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Script;

/// <summary>The result of <c>Script/Run</c>.</summary>
/// <param name="ExitCode">The exit code of the program.</param>
/// <param name="StandardOutput">The standard output, decoded as UTF-8.</param>
/// <param name="StandardError">The standard error, decoded as UTF-8.</param>
/// <param name="Truncated">Whether an output may be incomplete, as when it passed its limit.</param>
/// <param name="Duration">How long the program ran.</param>
public sealed record ScriptRunResultV1(
	int ExitCode,
	string StandardOutput,
	string StandardError,
	bool Truncated,
	TimeSpan Duration) : BaseResult;
