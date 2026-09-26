// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The content of every file the converter needs, read before anything is converted, deleted or written.
/// </summary>
internal sealed class SourceContents
{
	private SourceContents(IReadOnlyList<LegacySource> templates, string indexText, byte[] license)
	{
		Templates = templates;
		IndexText = indexText;
		License = license;
	}

	/// <summary>
	/// Gets the template files in the ordinal order of their names.
	/// </summary>
	internal IReadOnlyList<LegacySource> Templates { get; }

	/// <summary>
	/// Gets the text of the legacy index.
	/// </summary>
	internal string IndexText { get; }

	/// <summary>
	/// Gets the bytes of the licence file.
	/// </summary>
	internal byte[] License { get; }

	/// <summary>
	/// Reads the template files, the index and the licence file of a source directory.
	/// </summary>
	/// <param name="directory">The classified source directory, which holds an index and a licence file.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before each file.</param>
	/// <param name="contents">The content when every file was read; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when a file could not be read or is not valid UTF-8; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when every file was read.</returns>
	/// <remarks>
	/// <para>
	/// The files are read in the order of processing: the templates in the ordinal order of their names, then the index; the
	/// first file that is not valid UTF-8 is the one reported. A template file whose name is not a valid template name is
	/// not read, because it is not converted. The licence file is read as bytes and never decoded. The decoded text keeps a
	/// leading byte-order mark, which the importer drops.
	/// </para>
	/// </remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	internal static bool TryLoad(
		SourceDirectory directory,
		CancellationToken cancellationToken,
		[NotNullWhen(true)] out SourceContents? contents,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(directory);

		contents = null;
		List<LegacySource> templates = [];

		foreach (string fileName in directory.TemplateFiles)
		{
			cancellationToken.ThrowIfCancellationRequested();

			LegacySource template = new() { FileName = fileName };
			if (!TemplateNames.IsValid(template.TemplateName))
			{
				templates.Add(template);
				continue;
			}

			if (!SourceFileReader.TryReadText(Path.Combine(directory.Location, fileName), fileName, out string? text, out error))
			{
				return false;
			}

			templates.Add(template with { Text = text });
		}

		cancellationToken.ThrowIfCancellationRequested();

		if (!SourceFileReader.TryReadText(Path.Combine(directory.Location, BundleNames.INDEX_FILE), BundleNames.INDEX_FILE, out string? indexText, out error))
		{
			return false;
		}

		if (!SourceFileReader.TryReadBytes(Path.Combine(directory.Location, BundleNames.LICENSE_FILE), BundleNames.LICENSE_FILE, out byte[]? license, out error))
		{
			return false;
		}

		contents = new SourceContents(templates, indexText, license);
		error = null;
		return true;
	}
}
