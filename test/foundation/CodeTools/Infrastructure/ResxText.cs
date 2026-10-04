// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools;

/// <summary>
/// Writes <c>.resx</c> documents for the translation files the generator tests hand to the harness.
/// </summary>
internal static class ResxText
{
	/// <summary>
	/// Writes a resx document with the given entries, one per line, escaping the text.
	/// </summary>
	/// <param name="entries">The (name, value) pairs, in order; a name may repeat.</param>
	/// <returns>The document text.</returns>
	public static string Create(params (string Key, string Value)[] entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		StringBuilder builder = new();
		builder.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n");

		foreach ((string key, string value) in entries)
		{
			builder.Append("  <data name=\"").Append(Escape(key)).Append("\" xml:space=\"preserve\"><value>").Append(Escape(value)).Append("</value></data>\n");
		}

		return builder.Append("</root>\n").ToString();
	}

	private static string Escape(string text)
		=> text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
}
