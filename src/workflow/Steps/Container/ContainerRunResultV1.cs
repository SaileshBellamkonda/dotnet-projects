// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>How a container ended.</summary>
/// <param name="ExitCode">The exit code of its main process.</param>
/// <param name="Logs">What it wrote to standard output and standard error, with the secrets of the image taken out.</param>
/// <param name="Truncated">Whether the start of the logs was cut.</param>
public sealed record ContainerRunResultV1(long ExitCode, string Logs, bool Truncated) : BaseResult;
