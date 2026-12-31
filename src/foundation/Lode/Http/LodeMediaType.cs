// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Http;

/// <summary>
/// The media type of a Lode document.
/// </summary>
internal static class LodeMediaType
{
	/// <summary>The name of the media type.</summary>
	public const string NAME = "application/vnd.goldbull.lode";

	/// <summary>Tells whether a body of a content type is read as Lode.</summary>
	/// <param name="type">The <c>Content-Type</c>, if there is one.</param>
	/// <returns><see langword="true"/> for the Lode type or a <c>+lode</c> type whose charset, if named, is UTF-8.</returns>
	public static bool IsLode(MediaTypeHeaderValue? type)
		=> type?.MediaType is { } name
			&& (name.Equals(NAME, StringComparison.OrdinalIgnoreCase)
				|| (name.StartsWith("application/", StringComparison.OrdinalIgnoreCase) && name.EndsWith("+lode", StringComparison.OrdinalIgnoreCase)))
			&& (type.CharSet is null || type.CharSet.Trim('"').Equals("utf-8", StringComparison.OrdinalIgnoreCase));
}
