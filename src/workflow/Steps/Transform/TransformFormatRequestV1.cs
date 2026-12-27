// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The input of <c>Transform/Format</c>.</summary>
/// <param name="Format">The format to write.</param>
/// <param name="Value">The value to write. CSV needs an array of objects or of arrays.</param>
/// <param name="Csv">How to write CSV; the defaults when <see langword="null"/>. Other formats ignore it.</param>
/// <param name="XmlRootName">
/// The name of the root element that holds <paramref name="Value"/>. When <see langword="null"/>, <paramref name="Value"/> must be an object with one
/// member, which becomes the root. An array below a named root gives one <c>item</c> element for each of its items. Other formats ignore it.
/// </param>
/// <param name="Indented">Whether XML and JSON are written with indentation.</param>
/// <param name="DestinationPath">The file to write, replacing one that exists, or <see langword="null"/> to return the text.</param>
public sealed record TransformFormatRequestV1(
	TransformFormat Format,
	JsonNode Value,
	CsvOptionsV1? Csv = null,
	string? XmlRootName = null,
	bool Indented = false,
	string? DestinationPath = null) : BaseInput;
