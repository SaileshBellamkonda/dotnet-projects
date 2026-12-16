// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

internal static partial class ThirdPartyNoticeRules
{
	/// <summary>
	/// Finds the lines that claim the provenance of a product that no heading of the notices file covers.
	/// </summary>
	/// <param name="headings">The headings of the notices file.</param>
	/// <param name="sources">
	/// The files to judge: the repository-relative path and the text of each. A file that <see cref="IsScannedSource"/> refuses is
	/// skipped, so the caller may hand over every file it has.
	/// </param>
	/// <returns>
	/// One message per offending line, <c>path:line: text</c>, with a one-based line number and the text of the line trimmed and cut
	/// to 120 characters; empty when every product named after a provenance phrase has a section. A product is covered when a
	/// heading contains its name, in any case, and the lines that name a covered product are not reported.
	/// </returns>
	public static List<string> FindSourceViolations(IReadOnlyList<string> headings, IEnumerable<(string Path, string Text)> sources)
	{
		ArgumentNullException.ThrowIfNull(headings);
		ArgumentNullException.ThrowIfNull(sources);

		List<string> uncovered =
		[
			.. ProvenanceProducts.Where(product => !headings.Any(heading => heading.Contains(product, StringComparison.OrdinalIgnoreCase)))
		];
		List<string> violations = [];

		if (uncovered.Count == 0)
		{
			return violations;
		}

		foreach ((string path, string text) in sources)
		{
			if (!IsScannedSource(path))
			{
				continue;
			}

			string[] lines = text.Split('\n');

			for (int index = 0; index < lines.Length; index++)
			{
				string line = lines[index].TrimEnd('\r');

				if (uncovered.Any(product => ClaimsProvenance(line, product)))
				{
					string trimmed = line.Trim();
					violations.Add($"{path}:{index + 1}: {(trimmed.Length > MAX_QUOTED_LENGTH ? trimmed[..MAX_QUOTED_LENGTH] : trimmed)}");
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Reports whether the source rule judges a file.
	/// </summary>
	/// <param name="path">The repository-relative path, with forward slashes.</param>
	/// <returns>
	/// <see langword="true"/> when the file lies below one of <see cref="ScannedFolders"/>, has one of <see cref="ScannedExtensions"/>
	/// (in any case), and is not one of <see cref="ExemptFiles"/>.
	/// </returns>
	public static bool IsScannedSource(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		return !ExemptFiles.Contains(path, StringComparer.Ordinal)
			&& ScannedFolders.Any(folder => path.StartsWith(folder + "/", StringComparison.Ordinal))
			&& ScannedExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Reports whether a line names a product after one of the provenance phrases.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="product">The product name.</param>
	/// <returns>
	/// <see langword="true"/> when a phrase occurs in the line as whole words, in any case, and the product occurs after the end of it,
	/// in any case, other than as the name of the TextFSM format. The first whole-word occurrence of a phrase decides, because a later
	/// one leaves less text to search.
	/// </returns>
	private static bool ClaimsProvenance(string line, string product)
	{
		foreach (string phrase in ProvenancePhrases)
		{
			int start = IndexOfWords(line, phrase);

			if (start >= 0 && NamesProduct(line, start + phrase.Length, product))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Finds the first occurrence of a phrase that neither continues a longer word before it nor into one after it.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="phrase">The phrase.</param>
	/// <returns>The index of the occurrence, or -1; <c>ported</c> is not found in <c>imported</c> or <c>supported</c>.</returns>
	private static int IndexOfWords(string line, string phrase)
	{
		int index = line.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);

		while (index >= 0)
		{
			int end = index + phrase.Length;

			if ((index == 0 || !IsWordCharacter(line[index - 1])) && (end == line.Length || !IsWordCharacter(line[end])))
			{
				return index;
			}

			index = line.IndexOf(phrase, index + 1, StringComparison.OrdinalIgnoreCase);
		}

		return -1;
	}

	/// <summary>
	/// Reports whether a product is named from a position on, other than as the name of a file format.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="from">The index at which the search starts.</param>
	/// <param name="product">The product name.</param>
	/// <returns>
	/// <see langword="true"/> when the product occurs at or after the position, in any case, and at least one occurrence is not a
	/// format name; a format name does not hide a later occurrence.
	/// </returns>
	private static bool NamesProduct(string line, int from, string product)
	{
		int index = line.IndexOf(product, from, StringComparison.OrdinalIgnoreCase);

		while (index >= 0)
		{
			if (!IsFormatName(line, index, product))
			{
				return true;
			}

			index = line.IndexOf(product, index + product.Length, StringComparison.OrdinalIgnoreCase);
		}

		return false;
	}

	/// <summary>
	/// Reports whether an occurrence of a product is only the name of the file format that it reads: the <c>.textfsm</c> file
	/// extension, or TextFSM followed by <c>format</c>, <c>template format</c>, <c>syntax</c> or <c>template syntax</c>.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="index">The index of the occurrence.</param>
	/// <param name="product">The product name.</param>
	/// <returns>
	/// <see langword="true"/> for TextFSM in one of those two forms; always <see langword="false"/> for another product, and for
	/// TextFSM followed by anything else (<c>templates</c>, <c>engine</c>, <c>library</c>), so the exemption stays narrow.
	/// </returns>
	private static bool IsFormatName(string line, int index, string product)
	{
		if (!string.Equals(product, FORMAT_PRODUCT, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		return (index > 0 && line[index - 1] == '.') || FormatNameSuffix().IsMatch(line.AsSpan(index + product.Length));
	}

	/// <summary>
	/// Reports whether a character can continue a word: a letter, a digit or an underscore.
	/// </summary>
	/// <param name="character">The character.</param>
	/// <returns><see langword="true"/> for a letter, a digit or an underscore.</returns>
	private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';
}
