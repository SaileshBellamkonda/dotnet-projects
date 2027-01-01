// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Processes;

/// <summary>
/// Represents how a started command ended.
/// </summary>
/// <param name="ExitCode">The exit code, or <see langword="null"/> when the command did not run to its end.</param>
/// <param name="Failure">Why the command did not run to its end, otherwise <see langword="null"/>.</param>
public sealed record ProcessResult(int? ExitCode, string? Failure);
