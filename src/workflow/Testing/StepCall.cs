// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>One run of a step in a test environment, of a fake or of a real step.</summary>
/// <param name="Name">The name the step was scheduled under.</param>
/// <param name="Version">The version the step was scheduled under, or <see langword="null"/> when it names none.</param>
/// <param name="Input">The JSON array of the arguments of the step, or <see langword="null"/> when it was given none.</param>
/// <param name="InstanceId">The instance of the workflow that scheduled the step.</param>
public sealed record StepCall(string Name, string? Version, string? Input, string InstanceId);
