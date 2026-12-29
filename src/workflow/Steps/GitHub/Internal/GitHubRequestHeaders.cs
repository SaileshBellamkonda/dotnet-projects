// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The headers that every request to GitHub carries.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitHubRequestHeaders
{
	/// <summary>The newest version of the REST API, which a connection without <c>ApiVersion</c> gets.</summary>
	public const string DEFAULT_API_VERSION = "2026-03-10";

	private const string VERSION_HEADER = "X-GitHub-Api-Version";

	private const string MEDIA_TYPE = "application/vnd.github+json";

	// GitHub refuses a request without a user agent
	private const string USER_AGENT = "GoldBull.Workflow.Steps.GitHub";

	/// <summary>Adds the media type, the user agent and the API version of a connection to a request.</summary>
	/// <param name="request">The request.</param>
	/// <param name="connection">The connection of the request.</param>
	/// <exception cref="InvalidOperationException">The <c>ApiVersion</c> setting of the connection is not a date.</exception>
	public static void Add(HttpRequestMessage request, ConnectionDefinition connection)
	{
		string version = connection.GetOptional(GitHubConnectionType.API_VERSION) ?? DEFAULT_API_VERSION;
		if (!DateOnly.TryParseExact(version, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
		{
			// The value is left out: a secret can end up under the wrong key
			throw new InvalidOperationException(
				$"The setting '{GitHubConnectionType.API_VERSION}' of the connection '{connection.Name}' is not a date in the form yyyy-MM-dd.");
		}

		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MEDIA_TYPE));
		request.Headers.UserAgent.ParseAdd(USER_AGENT);
		request.Headers.Add(VERSION_HEADER, version);
	}
}
