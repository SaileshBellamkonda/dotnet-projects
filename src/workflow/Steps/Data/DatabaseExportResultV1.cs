// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>What the <c>Database/Export</c> step wrote.</summary>
/// <param name="RowCount">The number of rows of the result, without the CSV header row.</param>
/// <param name="ByteCount">The size of the file in bytes.</param>
/// <param name="Sha256">The SHA-256 of the file in lower case hexadecimal.</param>
public sealed record DatabaseExportResultV1(long RowCount, long ByteCount, string Sha256);
