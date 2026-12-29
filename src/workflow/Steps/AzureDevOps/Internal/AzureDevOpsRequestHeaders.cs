// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>The headers of every request to Azure DevOps.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureDevOpsRequestHeaders
{
	private const string MEDIA_TYPE = "application/json";

	private const string USER_AGENT = "GoldBull.Workflow.Steps.AzureDevOps";

	/// <summary>Adds the media type and the user agent to a request.</summary>
	/// <param name="request">The request.</param>
	public static void Add(HttpRequestMessage request)
	{
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MEDIA_TYPE));
		request.Headers.UserAgent.ParseAdd(USER_AGENT);
	}
}
