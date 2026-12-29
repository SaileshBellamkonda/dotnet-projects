// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The input of <c>Transform/Parse</c>.</summary>
/// <param name="Format">The format of <paramref name="Source"/>.</param>
/// <param name="Source">The text to read, or the file that holds it.</param>
/// <param name="Csv">How to read CSV; the defaults when <see langword="null"/>. Other formats ignore it.</param>
/// <param name="Select">A JMESPath expression applied to the parsed value, or <see langword="null"/> to return all of it.</param>
public sealed record TransformParseRequestV1(
	TransformFormat Format,
	FileContentV1 Source,
	CsvOptionsV1? Csv = null,
	string? Select = null) : BaseInput;
