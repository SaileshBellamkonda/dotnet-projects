// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ui;

/// <summary>
/// Puts route templates in a form in which two templates that answer the same addresses are equal.
/// </summary>
/// <remarks>
/// <para>
/// A page with a route template that another page has too makes the router of the browser fail to build its table of
/// routes, and a server answer every address with an error. The host check compares the templates of its pages with
/// this form to name such a pair at start-up.
/// </para>
/// </remarks>
internal static class UiRouteTemplates
{
	/// <summary>Normalizes a route template.</summary>
	/// <param name="template">The template of a <c>[Route]</c> attribute.</param>
	/// <returns>
	/// The template in lower case, with a leading slash and without a trailing one, in which every parameter, with its
	/// constraint or its question mark, is <c>{}</c> and every catch-all parameter is <c>{*}</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A catch-all parameter takes the rest of the address, a plain one a single segment, so <c>{*path}</c> and
	/// <c>{path}</c> stay different. A constraint is not compared: two parameters of one segment count as one however they
	/// are constrained.
	/// </para>
	/// </remarks>
	public static string Normalize(string template)
	{
		ArgumentNullException.ThrowIfNull(template);

		StringBuilder normalized = new(template.Length);
		int depth = 0;
		bool catchAll = false;

		foreach (char character in template.Trim().Trim('/'))
		{
			if (character == '{')
			{
				if (depth++ == 0)
				{
					catchAll = false;
					normalized.Append('{');
				}

				continue;
			}

			if (depth == 0)
			{
				normalized.Append(char.ToLowerInvariant(character));
				continue;
			}

			if (character == '}' && --depth == 0)
			{
				normalized.Append(catchAll ? "*}" : "}");
				continue;
			}

			// The stars stand first in the parameter: {*name} and {**name}.
			if (character == '*' && depth == 1 && normalized[^1] == '{')
			{
				catchAll = true;
			}
		}

		return "/" + normalized;
	}
}
