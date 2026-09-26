// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Decides whether a source prefix is acceptable: the text put before a legacy file name to form the source path of the
/// change notice.
/// </summary>
internal static class PrefixRules
{
	/// <summary>
	/// Checks a source prefix.
	/// </summary>
	/// <param name="prefix">The prefix.</param>
	/// <returns>
	/// <see langword="null"/> when the prefix is acceptable; otherwise a one-line reason. A prefix is acceptable when it is
	/// empty, or ends with <c>/</c> and neither starts with a blank (a space or a tab) nor contains a control character, so
	/// that the source path it forms obeys the rules of the importer.
	/// </returns>
	internal static string? Validate(string prefix)
	{
		ArgumentNullException.ThrowIfNull(prefix);

		if (prefix.Length == 0)
		{
			return null;
		}

		if (prefix[^1] != '/')
		{
			return "invalid --source-prefix: it must be empty or end with '/'";
		}

		if (prefix[0] is ' ' or '\t')
		{
			return "invalid --source-prefix: it must not start with a blank";
		}

		foreach (char c in prefix)
		{
			if (char.IsControl(c))
			{
				return "invalid --source-prefix: it must not contain a control character";
			}
		}

		return null;
	}
}
