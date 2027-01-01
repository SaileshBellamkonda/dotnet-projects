// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// Represents the end of a build.
/// </summary>
/// <param name="Status">Whether the build succeeded, failed or did not run.</param>
/// <param name="ExitCode">The exit code, or <see langword="null"/> when the build did not run to its end.</param>
/// <param name="LogPath">The file of the build output; it does not exist when the build never started.</param>
/// <param name="Detail">Why the build did not run, otherwise <see langword="null"/>.</param>
public sealed record BuildRunResult(BuildRunStatus Status, int? ExitCode, string LogPath, string? Detail);
