// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads the platform file given with <c>--platforms</c>: the names of the platforms whose catalog entries and templates the
/// bundle keeps.
/// </summary>
/// <remarks>
/// <para>
/// The file is UTF-8 with LF or CRLF line ends and an optional byte-order mark. Each line holds one platform name or nothing.
/// A <c>#</c> starts a comment that runs to the end of the line, white space around the name is dropped, and a blank line is
/// ignored. A name is lower-case letters, digits and underscores, as the names of the device-type platforms are. A name may be
/// followed by the marker <c>no-templates</c>, which declares that the collection has no template for the platform on purpose.
/// A name that is not valid, a name listed twice, anything else after the name and a file without a name are errors.
/// </para>
/// </remarks>
internal static class PlatformFileReader
{
	/// <summary>
	/// The marker that follows a platform name to declare that the collection has no template for the platform on purpose.
	/// </summary>
	internal const string NO_TEMPLATES_MARKER = "no-templates";

	private const char COMMENT_MARK = '#';

	private static readonly char[] _separators = [' ', '\t', '\r'];

	/// <summary>
	/// Reads the platform file.
	/// </summary>
	/// <param name="path">The path of the platform file, as the command line gave it.</param>
	/// <param name="list">The platforms when the file was read and is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when it was not; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the file was read and is valid.</returns>
	/// <remarks>
	/// The file name goes into the change notice of the catalog, so a name with a control character is refused.
	/// </remarks>
	internal static bool TryLoad(string path, [NotNullWhen(true)] out PlatformList? list, [NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(path);

		list = null;

		if (!File.Exists(path))
		{
			error = Directory.Exists(path)
				? "the platform file '" + path + "' is a directory"
				: "the platform file '" + path + "' does not exist";
			return false;
		}

		string fileName = Path.GetFileName(path);
		foreach (char c in fileName)
		{
			if (char.IsControl(c))
			{
				error = "the name of the platform file '" + path + "' contains a control character";
				return false;
			}
		}

		if (!SourceFileReader.TryReadText(path, path, out string? text, out error))
		{
			return false;
		}

		if (!TryParse(text, path, out IReadOnlyList<PlatformEntry>? entries, out error))
		{
			return false;
		}

		list = new PlatformList { FileName = fileName, Entries = entries };
		error = null;
		return true;
	}

	/// <summary>
	/// Reads the text of a platform file.
	/// </summary>
	/// <param name="text">The text; a leading byte-order mark is dropped.</param>
	/// <param name="displayName">The name of the file shown in the message of an error.</param>
	/// <param name="entries">The platforms in the order of the file when the text is valid; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason that names the line when the text is not valid; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the text is valid.</returns>
	internal static bool TryParse(
		string text,
		string displayName,
		[NotNullWhen(true)] out IReadOnlyList<PlatformEntry>? entries,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(displayName);

		entries = null;

		if (text.Length > 0 && text[0] == SourceFileReader.BYTE_ORDER_MARK)
		{
			text = text[1..];
		}

		List<PlatformEntry> found = [];
		Dictionary<string, int> firstLines = new(StringComparer.Ordinal);
		string[] lines = text.Split('\n');

		for (int i = 0; i < lines.Length; i++)
		{
			int lineNumber = i + 1;
			string line = lines[i];
			int comment = line.IndexOf(COMMENT_MARK, StringComparison.Ordinal);
			if (comment >= 0)
			{
				line = line[..comment];
			}

			string[] tokens = line.Split(_separators, StringSplitOptions.RemoveEmptyEntries);
			if (tokens.Length == 0)
			{
				continue;
			}

			string name = tokens[0];
			if (!IsValidName(name))
			{
				error = Describe(displayName, lineNumber, "'" + DiagnosticText.Cut(name) + "' is not a valid platform name (lower-case letters, digits and underscores)");
				return false;
			}

			bool noTemplates = tokens.Length > 1;
			if (noTemplates && !string.Equals(tokens[1], NO_TEMPLATES_MARKER, StringComparison.Ordinal))
			{
				error = Describe(displayName, lineNumber, "unexpected '" + DiagnosticText.Cut(tokens[1]) + "' after the platform name (only " + NO_TEMPLATES_MARKER + " may follow it)");
				return false;
			}

			if (tokens.Length > 2)
			{
				error = Describe(displayName, lineNumber, "unexpected '" + DiagnosticText.Cut(tokens[2]) + "' after " + NO_TEMPLATES_MARKER);
				return false;
			}

			if (firstLines.TryGetValue(name, out int firstLine))
			{
				error = Describe(displayName, lineNumber, "the platform '" + name + "' is already listed on line " + firstLine.ToString(CultureInfo.InvariantCulture));
				return false;
			}

			firstLines.Add(name, lineNumber);
			found.Add(new PlatformEntry { Name = name, NoTemplates = noTemplates, LineNumber = lineNumber });
		}

		if (found.Count == 0)
		{
			error = "the platform file '" + displayName + "' lists no platform";
			return false;
		}

		entries = found;
		error = null;
		return true;
	}

	private static bool IsValidName(string name)
	{
		foreach (char c in name)
		{
			if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
			{
				return false;
			}
		}

		return true;
	}

	private static string Describe(string displayName, int lineNumber, string problem)
	{
		return "invalid platform file '" + displayName + "': line " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": " + problem;
	}
}
