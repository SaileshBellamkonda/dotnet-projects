// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Writes the paths of the REST APIs, with every value of workflow input escaped.</summary>
internal static class JiraPaths
{
	/// <summary>Writes a value, such as the key of an issue, as one segment of a path.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The escaped segment.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="value"/> is <see langword="null"/>, empty, blank, <c>.</c> or <c>..</c>, or holds <c>/</c> or <c>\</c>, which no key or id
	/// of Jira does.
	/// </exception>
	public static string Segment(string value)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(value);
		if (value is "." or ".." || value.AsSpan().ContainsAny('/', '\\'))
		{
			throw new ArgumentException("A key or id in a path is not '.' or '..' and holds no '/' or '\\'.", nameof(value));
		}

		return Uri.EscapeDataString(value);
	}
}
