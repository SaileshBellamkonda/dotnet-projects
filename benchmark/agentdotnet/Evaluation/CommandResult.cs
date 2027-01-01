// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// The outcome of one command.
/// </summary>
/// <param name="ExitCode">The exit code of the process.</param>
/// <param name="Elapsed">The wall time from the start of the process to its exit.</param>
/// <param name="OutputBytes">The bytes written to standard output and standard error.</param>
/// <param name="OutputLines">The lines written to standard output and standard error.</param>
/// <param name="FirstLine">The first line of standard output, or <see langword="null"/> when there was none.</param>
internal sealed record CommandResult(int ExitCode, TimeSpan Elapsed, long OutputBytes, long OutputLines, string? FirstLine);
