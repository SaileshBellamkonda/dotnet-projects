// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Represents the content of one TRX report.
/// </summary>
/// <param name="Passed">The number of passed tests.</param>
/// <param name="Failed">The number of tests that neither passed nor were skipped.</param>
/// <param name="Skipped">The number of tests that were not executed.</param>
/// <param name="Failures">The failed tests.</param>
internal sealed record TrxSummary(int Passed, int Failed, int Skipped, IReadOnlyList<TestFailure> Failures);
