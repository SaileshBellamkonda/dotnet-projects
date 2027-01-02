// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Image references, compared as text: no registry is added, so that what is allowed is what was written.</summary>
internal static partial class ImageReference
{
	/// <summary>Says whether a text is an image with a tag or a digest.</summary>
	public static bool IsImage(string text) => text.Length <= 512 && Image().IsMatch(text);

	/// <summary>Says whether a text can be an entry of the list: an image, or one with <c>*</c> in its last part.</summary>
	/// <remarks>A <c>*</c> before the last <c>/</c> would reach other registries and owners, and one in a name without <c>/</c> every image of the hub.</remarks>
	public static bool IsPattern(string text)
	{
		int last = text.LastIndexOf('/');
		int first = text.IndexOf('*', StringComparison.Ordinal);
		if (first >= 0 && (first < last || (last < 0 && first < text.IndexOf(':', StringComparison.Ordinal))))
		{
			return false;
		}

		return IsImage(text.Replace('*', 'a'));
	}

	/// <summary>Says whether an image is what an entry allows.</summary>
	public static bool Matches(string image, string pattern)
		=> Regex.IsMatch(
			image,
			"^" + Regex.Escape(pattern).Replace("\\*", "[^/:@]*", StringComparison.Ordinal) + "\\z",
			RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

	[GeneratedRegex(
		@"^(?:[A-Za-z0-9][A-Za-z0-9.-]*(?::[0-9]{1,5})?/)?(?:[a-z0-9][a-z0-9._-]*/)*[a-z0-9][a-z0-9._-]*(?::[A-Za-z0-9_][A-Za-z0-9._-]{0,127}(?:@sha256:[0-9a-f]{64})?|@sha256:[0-9a-f]{64})\z",
		RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
	private static partial Regex Image();
}
