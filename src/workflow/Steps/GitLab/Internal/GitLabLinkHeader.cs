// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Reads where the next page of a list is from the <c>Link</c> header of an answer.</summary>
internal static class GitLabLinkHeader
{
	/// <summary>Gives the query of the next page.</summary>
	/// <param name="response">The answer that holds a page.</param>
	/// <param name="page">The address of that page.</param>
	/// <returns>The query of the link with the relation <c>next</c>, with its <c>?</c>, or <see langword="null"/> when there is no further page.</returns>
	/// <remarks>
	/// Only the query is taken. GitLab writes these links with another path, such as the id of a project for its path, and the path limits of a connection
	/// would refuse that; nor does a step follow an address that the service chose.
	/// </remarks>
	public static string? NextQuery(HttpResponseMessage response, Uri page)
	{
		if (!response.Headers.NonValidated.TryGetValues("Link", out HeaderStringValues values))
		{
			return null;
		}

		foreach (string value in values)
		{
			if (NextLink(value) is { } link && Uri.TryCreate(page, link, out Uri? next) && next.Query.Length > 1)
			{
				return next.Query;
			}
		}

		return null;
	}

	// The header is a list of "<address>; rel="next"" entries. An address can hold a comma, so the brackets mark the entries.
	private static string? NextLink(string value)
	{
		int open = value.IndexOf('<', StringComparison.Ordinal);
		while (open >= 0)
		{
			int close = value.IndexOf('>', open + 1);
			if (close < 0)
			{
				break;
			}

			int following = value.IndexOf('<', close + 1);
			if (value.AsSpan(close + 1, (following < 0 ? value.Length : following) - close - 1).Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase))
			{
				return value[(open + 1)..close];
			}

			open = following;
		}

		return null;
	}
}
