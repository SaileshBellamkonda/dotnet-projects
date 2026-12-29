// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>The headers of every request to Jira.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class JiraRequestHeaders
{
	private const string MEDIA_TYPE = "application/json";

	private const string USER_AGENT = "GoldBull.Workflow.Steps.Jira";

	// Says whether the credential was taken
	private const string LOGIN_HEADER = "X-Seraph-LoginReason";

	/// <summary>Adds the media type and the user agent to a request.</summary>
	/// <param name="request">The request.</param>
	public static void Add(HttpRequestMessage request)
	{
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MEDIA_TYPE));
		request.Headers.UserAgent.ParseAdd(USER_AGENT);
	}

	/// <summary>Says whether Jira did not take the credential of a request.</summary>
	/// <param name="response">The answer.</param>
	/// <returns><see langword="true"/> when the header <c>X-Seraph-LoginReason</c> says so.</returns>
	/// <remarks>Jira can answer such a request with status 200 and what it shows to nobody, such as an empty list.</remarks>
	public static bool NotSignedIn(HttpResponseMessage response)
		=> response.Headers.TryGetValues(LOGIN_HEADER, out IEnumerable<string>? values)
			&& values.Any(static value => value.Contains("AUTHENTICATED_FAILED", StringComparison.OrdinalIgnoreCase)
				|| value.Contains("AUTHENTICATION_DENIED", StringComparison.OrdinalIgnoreCase));
}
