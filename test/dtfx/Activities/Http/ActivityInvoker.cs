// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Calls the activity method that belongs to an HTTP verb, so a test can cover all five verbs with one theory.
/// </summary>
internal static class ActivityInvoker
{
	/// <summary>The verbs the activities cover, spelled as <see cref="FakeJsonHttpClient"/> records them.</summary>
	public static readonly string[] Verbs = ["GET", "POST", "PUT", "PATCH", "DELETE"];

	/// <summary>
	/// Runs the activity for a verb.
	/// </summary>
	/// <param name="activities">The activities.</param>
	/// <param name="verb">The verb, one of <see cref="Verbs"/>.</param>
	/// <param name="request">The request.</param>
	/// <returns>The activity's response.</returns>
	public static Task<JsonHttpResponseV1> InvokeAsync(IJsonHttpActivities activities, string verb, JsonHttpRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(activities);

		return verb switch
		{
			"GET" => activities.GetV1Async(request),
			"POST" => activities.PostV1Async(request),
			"PUT" => activities.PutV1Async(request),
			"PATCH" => activities.PatchV1Async(request),
			"DELETE" => activities.DeleteV1Async(request),
			_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Not an HTTP verb of the activity family."),
		};
	}
}
