// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The input of <c>Transform/Convert</c>.</summary>
/// <param name="From">The format of <paramref name="Source"/>.</param>
/// <param name="To">The format to write.</param>
/// <param name="Source">The text to read, or the file that holds it.</param>
/// <param name="Csv">How to read and write CSV; the defaults when <see langword="null"/>.</param>
/// <param name="XmlRootName">
/// The name of the root element when <paramref name="To"/> is XML, as <c>XmlRootName</c> of <c>Transform/Format</c>. CSV and JSON arrays need it,
/// and each of their items becomes an <c>item</c> element. Other formats ignore it.
/// </param>
/// <param name="DestinationPath">The file to write, replacing one that exists, or <see langword="null"/> to return the text.</param>
public sealed record TransformConvertRequestV1(
	TransformFormat From,
	TransformFormat To,
	FileContentV1 Source,
	CsvOptionsV1? Csv = null,
	string? XmlRootName = null,
	string? DestinationPath = null) : BaseInput;
