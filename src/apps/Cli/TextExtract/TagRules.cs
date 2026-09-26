// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Decides which release tag goes into the change notices, and whether a tag is acceptable.
/// </summary>
internal static class TagRules
{
	/// <summary>
	/// Checks a tag.
	/// </summary>
	/// <param name="tag">The tag.</param>
	/// <returns>
	/// <see langword="null"/> when the tag is acceptable; otherwise a one-line reason. A tag is not acceptable when it is
	/// empty, has a leading or trailing blank (a space or a tab), or contains a control character.
	/// </returns>
	internal static string? Validate(string tag)
	{
		ArgumentNullException.ThrowIfNull(tag);

		if (tag.Length == 0)
		{
			return "the tag is empty";
		}

		if (tag[0] is ' ' or '\t' || tag[^1] is ' ' or '\t')
		{
			return "the tag has a leading or trailing blank";
		}

		foreach (char c in tag)
		{
			if (char.IsControl(c))
			{
				return "the tag contains a control character";
			}
		}

		return null;
	}

	/// <summary>
	/// Determines the tag of the run.
	/// </summary>
	/// <param name="explicitTag">The tag given with <c>--tag</c>, or <see langword="null"/>.</param>
	/// <param name="sourceDirectory">The source directory, which holds the version file.</param>
	/// <param name="tag">The tag when one was found and is acceptable; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when no acceptable tag was found; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the run has an acceptable tag.</returns>
	/// <remarks>
	/// <para>
	/// A tag given with <c>--tag</c> is taken as it is, and the version file is not read. Without the option the tag is the
	/// first line of the version file (a line ends at a line feed, a carriage return or the end of the file), read as UTF-8
	/// with a leading byte-order mark dropped and with the spaces and tabs at both ends removed. An absent version file, a
	/// version file that is not valid UTF-8 and an unacceptable first line all fail.
	/// </para>
	/// </remarks>
	internal static bool TryResolve(
		string? explicitTag,
		string sourceDirectory,
		[NotNullWhen(true)] out string? tag,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(sourceDirectory);

		tag = null;

		if (explicitTag is not null)
		{
			string? problem = Validate(explicitTag);
			if (problem is not null)
			{
				error = "invalid --tag: " + problem;
				return false;
			}

			tag = explicitTag;
			error = null;
			return true;
		}

		string versionPath = Path.Combine(sourceDirectory, BundleNames.VERSION_FILE);
		if (!File.Exists(versionPath))
		{
			error = "no tag: --tag was not given and the source directory has no " + BundleNames.VERSION_FILE + " file";
			return false;
		}

		if (!SourceFileReader.TryReadText(versionPath, BundleNames.VERSION_FILE, out string? text, out error))
		{
			return false;
		}

		if (text.Length > 0 && text[0] == SourceFileReader.BYTE_ORDER_MARK)
		{
			text = text[1..];
		}

		int lineEnd = text.AsSpan().IndexOfAny('\r', '\n');
		string firstLine = (lineEnd < 0 ? text : text[..lineEnd]).Trim(' ', '\t');

		string? lineProblem = Validate(firstLine);
		if (lineProblem is not null)
		{
			error = "invalid tag in " + BundleNames.VERSION_FILE + ": " + lineProblem;
			return false;
		}

		tag = firstLine;
		error = null;
		return true;
	}
}
