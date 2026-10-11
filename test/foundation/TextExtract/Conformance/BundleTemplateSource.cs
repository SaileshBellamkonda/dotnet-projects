// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Provides the callback that a <see cref="TemplateLibrary"/> uses to fetch a template by name from a directory of converted
/// templates, so that every test that opens a bundle reads its templates in the same way.
/// </summary>
internal static class BundleTemplateSource
{
	/// <summary>Creates a template source over a directory: the name <c>x</c> is looked up as the file <c>x.textextract</c> in it.</summary>
	/// <param name="directory">The directory that holds the converted templates.</param>
	/// <returns>A function that gives the text of the named template, or <see langword="null"/> when the directory has no such file.</returns>
	internal static Func<string, string?> ForDirectory(string directory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		return name => Read(directory, name);
	}

	private static string? Read(string directory, string name)
	{
		string path = Path.Combine(directory, name + ConformanceBundle.TEMPLATE_EXTENSION);
		return File.Exists(path) ? Utf8Text.ReadAllText(path) : null;
	}
}
