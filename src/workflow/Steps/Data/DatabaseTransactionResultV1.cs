// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>What the <c>Database/Transaction</c> step committed.</summary>
/// <param name="RowsAffected">The number of rows each statement that ran has changed, in the order of the statements. A statement that reports no number has -1.</param>
/// <param name="Skipped">
/// Whether a statement with <see cref="DatabaseStatementV1.SkipRestIfNoRows"/> changed no row. The statements after it did not run; it and the ones before it are
/// committed.
/// </param>
public sealed record DatabaseTransactionResultV1(IReadOnlyList<int> RowsAffected, bool Skipped);
