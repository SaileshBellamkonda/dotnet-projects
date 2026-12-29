// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>How a Transform step reads or writes CSV.</summary>
/// <param name="Delimiter">The one character that separates fields.</param>
/// <param name="HasHeader">Whether the first row names the columns, which makes each row an object instead of an array.</param>
/// <param name="Trim">Whether white space around unquoted fields is removed when reading.</param>
/// <param name="EscapeFormulas">Whether text that a spreadsheet could run as a formula is prefixed with an apostrophe when writing.</param>
public sealed record CsvOptionsV1(string Delimiter = ",", bool HasHeader = true, bool Trim = false, bool EscapeFormulas = true);
