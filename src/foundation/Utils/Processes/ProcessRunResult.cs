// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Processes;

/// <summary>How a program ran with <see cref="ProcessRunner"/>.</summary>
/// <param name="ExitCode">The exit code. After the program was ended it says nothing about its work.</param>
/// <param name="StandardOutput">The standard output, decoded as UTF-8; empty when a target stream received it.</param>
/// <param name="StandardError">The standard error, decoded as UTF-8.</param>
/// <param name="Truncated">
/// Whether an output may be incomplete: it passed its limit, or a child of the program kept it open past the end of the
/// program.
/// </param>
/// <param name="TimedOut">Whether the program was ended because it ran past its timeout.</param>
/// <param name="Stop">Whether the program ended by itself, stopped when asked to, or was killed.</param>
/// <param name="Duration">How long the program ran.</param>
public sealed record ProcessRunResult(int ExitCode, string StandardOutput, string StandardError, bool Truncated, bool TimedOut, ProcessStop Stop, TimeSpan Duration);
