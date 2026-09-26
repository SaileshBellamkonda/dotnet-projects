// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// A legacy template file of the source directory and its text.
/// </summary>
internal sealed record LegacySource
{
	/// <summary>
	/// Gets the name of the file, extension included.
	/// </summary>
	internal required string FileName { get; init; }

	/// <summary>
	/// Gets the name of the template: the file name without the extension.
	/// </summary>
	internal string TemplateName => FileName[..^BundleNames.SOURCE_EXTENSION.Length];

	/// <summary>
	/// Gets the text of the file, or <see langword="null"/> when the template name is not valid and the file was therefore
	/// not read.
	/// </summary>
	internal string? Text { get; init; }
}
