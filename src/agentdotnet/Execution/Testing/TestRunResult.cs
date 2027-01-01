// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Represents the run of the selected test projects.
/// </summary>
/// <param name="Outcome">The combined outcome.</param>
/// <param name="Detail">What was left out, or why no project was run, otherwise <see langword="null"/>.</param>
/// <param name="Projects">The runs, in the order of the selection.</param>
public sealed record TestRunResult(CheckOutcome Outcome, string? Detail, IReadOnlyList<TestProjectResult> Projects);
