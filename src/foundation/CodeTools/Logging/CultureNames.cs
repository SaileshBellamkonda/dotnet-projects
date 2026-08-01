// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// What the name of a <c>.resx</c> file says about its culture.
/// </summary>
internal enum ResxKind
{
	/// <summary>The name has no culture: <c>Messages.resx</c>. Holds the neutral text of methods that have no message in the attribute.</summary>
	Neutral,

	/// <summary>The name ends in a culture the host knows: <c>Messages.de-AT.resx</c>. Holds translations.</summary>
	Culture,

	/// <summary>The name ends in something shaped like a culture that the host does not know: <c>Messages.deu-DE.resx</c>, <c>Messages.zz.resx</c>.</summary>
	MisspelledCulture,
}

/// <summary>
/// The culture names the host runtime knows, the same list the SDK uses to decide which <c>.resx</c> files become satellite assemblies.
/// </summary>
/// <remarks>
/// <c>CultureInfo.GetCultureInfo</c> is no test: on ICU hosts it creates a custom culture for <c>zz</c> or <c>xx-YY</c>. Only the
/// membership in <c>CultureInfo.GetCultures(CultureTypes.AllCultures)</c> says that a name is a culture. A host in invariant
/// globalization mode knows no cultures at all, which <see cref="HasData"/> reports.
/// </remarks>
internal sealed class KnownCultures
{
	private readonly HashSet<string> _names;

	/// <summary>
	/// Initializes a new instance of the <see cref="KnownCultures"/> class.
	/// </summary>
	/// <param name="names">The culture names; the invariant (empty) name is ignored.</param>
	public KnownCultures(IEnumerable<string> names) => _names = new HashSet<string>(names.Where(static name => name.Length > 0), StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Gets the cultures of the host runtime.
	/// </summary>
	public static KnownCultures Host { get; } = ReadHost();

	/// <summary>
	/// Gets a value indicating whether any culture is known. When it is <see langword="false"/> names can only be checked for shape.
	/// </summary>
	public bool HasData => _names.Count > 0;

	/// <summary>
	/// Determines whether a name is a known culture.
	/// </summary>
	/// <param name="name">The culture name, in any casing.</param>
	/// <returns><see langword="true"/> when the host knows the culture.</returns>
	public bool Contains(string name) => _names.Contains(name);

	private static KnownCultures ReadHost()
	{
		try
		{
			return new KnownCultures(CultureInfo.GetCultures(CultureTypes.AllCultures).Select(static culture => culture.Name));
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or NotSupportedException)
		{
			return new KnownCultures([]);
		}
	}
}

/// <summary>
/// Reads and normalizes culture names.
/// </summary>
/// <remarks>
/// A name is a BCP 47 style tag of ASCII subtags separated by hyphens: a two or three letter language, then optional subtags.
/// Normalizing fixes the casing the way .NET spells culture names (<c>zh-Hans-CN</c>). The runtime compares names
/// ignoring case, so the casing only matters for readable output. Whether a well-formed name is a real culture is a separate
/// question, answered by <see cref="KnownCultures"/>.
/// </remarks>
internal static class CultureNames
{
	private const string FILE_SUFFIX = ".resx";

	/// <summary>
	/// Normalizes a culture name.
	/// </summary>
	/// <param name="name">The name, in any casing.</param>
	/// <param name="normalized">The name with .NET casing when the name is valid.</param>
	/// <returns><see langword="true"/> when <paramref name="name"/> is a plausible culture name.</returns>
	public static bool TryNormalize(string name, out string normalized)
	{
		normalized = string.Empty;

		if (name.Length == 0)
		{
			return false;
		}

		string[] subtags = name.Split('-');
		StringBuilder builder = new();

		for (int i = 0; i < subtags.Length; i++)
		{
			string subtag = subtags[i];

			if (subtag.Length == 0 || subtag.Length > 8 || !subtag.All(IsAsciiLetterOrDigit))
			{
				return false;
			}

			if (i == 0 && (subtag.Length < 2 || subtag.Length > 3 || !subtag.All(IsAsciiLetter)))
			{
				return false;
			}

			if (i > 0)
			{
				builder.Append('-');
			}

			builder.Append(NormalizeSubtag(subtag, i));
		}

		normalized = builder.ToString();

		return true;
	}

	/// <summary>
	/// Gets the name with its last subtag removed, or <see langword="null"/> when there is nothing left to remove.
	/// </summary>
	/// <param name="normalized">A normalized culture name.</param>
	/// <returns>The parent name, for example <c>zh-Hans</c> for <c>zh-Hans-CN</c>.</returns>
	public static string? Parent(string normalized)
	{
		int dash = normalized.LastIndexOf('-');

		return dash < 0 ? null : normalized.Substring(0, dash);
	}

	/// <summary>
	/// Reads what the name of a <c>.resx</c> file says about its culture: <c>Name.&lt;culture&gt;.resx</c>.
	/// </summary>
	/// <param name="path">The file path.</param>
	/// <param name="cultures">The cultures to check the segment against.</param>
	/// <param name="culture">The normalized culture when the file is a <see cref="ResxKind.Culture"/> file.</param>
	/// <param name="segment">The text found where the culture belongs when the file is a <see cref="ResxKind.MisspelledCulture"/> file.</param>
	/// <param name="unverified"><see langword="true"/> when <paramref name="cultures"/> knows no culture, so the segment was only checked for shape.</param>
	/// <returns>How the file is used.</returns>
	/// <remarks>
	/// Only the last dotted segment before <c>.resx</c> counts, and only when something precedes it, so <c>de.resx</c> and
	/// <c>Resources.Home.resx</c> are neutral files. A segment that is shaped like a culture but is not one is a
	/// misspelled culture, never a translation.
	/// </remarks>
	public static ResxKind Classify(string path, KnownCultures cultures, out string? culture, out string? segment, out bool unverified)
	{
		culture = null;
		segment = null;
		unverified = false;

		string fileName = GetFileName(path);

		if (!fileName.EndsWith(FILE_SUFFIX, StringComparison.OrdinalIgnoreCase))
		{
			return ResxKind.Neutral;
		}

		string stem = fileName.Substring(0, fileName.Length - FILE_SUFFIX.Length);
		int dot = stem.LastIndexOf('.');

		if (dot <= 0)
		{
			return ResxKind.Neutral;
		}

		string text = stem.Substring(dot + 1);

		if (!TryNormalize(text, out string normalized))
		{
			return ResxKind.Neutral;
		}

		if (!cultures.HasData)
		{
			culture = normalized;
			unverified = true;

			return ResxKind.Culture;
		}

		if (cultures.Contains(normalized))
		{
			culture = normalized;

			return ResxKind.Culture;
		}

		segment = text;

		return ResxKind.MisspelledCulture;
	}

	/// <summary>
	/// Gets the last segment of a path written with either kind of separator.
	/// </summary>
	/// <param name="path">The path.</param>
	/// <returns>The file name.</returns>
	public static string GetFileName(string path)
	{
		int separator = path.LastIndexOfAny(['/', '\\']);

		return separator < 0 ? path : path.Substring(separator + 1);
	}

	private static string NormalizeSubtag(string subtag, int index)
	{
		if (index == 0)
		{
			return Lower(subtag);
		}

		if (subtag.Length == 4 && subtag.All(IsAsciiLetter))
		{
			return Upper(subtag.Substring(0, 1)) + Lower(subtag.Substring(1));
		}

		if (subtag.Length == 2 && subtag.All(IsAsciiLetter))
		{
			return Upper(subtag);
		}

		return Lower(subtag);
	}

	private static string Lower(string text) => new([.. text.Select(c => c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c)]);

	private static string Upper(string text) => new([.. text.Select(c => c is >= 'a' and <= 'z' ? (char)(c & ~0x20) : c)]);

	private static bool IsAsciiLetter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

	private static bool IsAsciiLetterOrDigit(char c) => IsAsciiLetter(c) || c is >= '0' and <= '9';
}
