// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Http;

/// <summary>
/// The telemetry of the HTTP helpers: the name of its meter and of what the OAuth2 token handler records on it.
/// </summary>
/// <remarks>
/// A host subscribes with <c>AddMeter(HttpTelemetry.METER_NAME)</c>. No client name, address, scope or client id is a tag.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class HttpTelemetry
{
	/// <summary>The name of the meter.</summary>
	public const string METER_NAME = "GoldBull.Http";

	/// <summary>The version of the meter.</summary>
	public const string VERSION = "V1";

	/// <summary>
	/// The counter of the times a request needed a token, tagged with <see cref="TAG_OAUTH2_OUTCOME"/>: <c>acquired</c>,
	/// <c>reused</c> (the cached token), <c>refreshed_after_401</c>, <c>failed</c> or <c>cancelled</c> (the request was
	/// cancelled while it waited for the token).
	/// </summary>
	public const string OAUTH2_TOKEN_REQUESTS = "http.oauth2.token.requests";

	/// <summary>The histogram of the duration of a call of the token endpoint in milliseconds.</summary>
	public const string OAUTH2_TOKEN_DURATION = "http.oauth2.token.duration";

	/// <summary>The tag of the outcome.</summary>
	public const string TAG_OAUTH2_OUTCOME = "http.oauth2.outcome";

	// Not disposed: it lives as long as the process.
	private static readonly Meter _meter = new(METER_NAME, VERSION);
	private static readonly Counter<long> _tokenRequests = _meter.CreateCounter<long>(OAUTH2_TOKEN_REQUESTS, description: "Tokens that requests needed, by outcome.");
	private static readonly Histogram<double> _tokenDuration = _meter.CreateHistogram<double>(OAUTH2_TOKEN_DURATION, "ms", "Duration of a call of the token endpoint.");

	internal static void TokenNeeded(string outcome) => _tokenRequests.Add(1, new KeyValuePair<string, object?>(TAG_OAUTH2_OUTCOME, outcome));

	internal static void TokenEndpointCalled(TimeSpan elapsed) => _tokenDuration.Record(elapsed.TotalMilliseconds);
}
