// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>What the <c>Database/BulkInsert</c> step committed.</summary>
/// <param name="RowsInserted">The number of rows the database reports as inserted. It is lower than the number of rows of the input when a trigger or a rule leaves rows out.</param>
public sealed record DatabaseBulkInsertResultV1(long RowsInserted);
