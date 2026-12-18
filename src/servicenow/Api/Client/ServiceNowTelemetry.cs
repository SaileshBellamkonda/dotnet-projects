// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Diagnostics.Metrics;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// The telemetry of the ServiceNow clients: the name of their meter and of what they record on it.
/// </summary>
/// <remarks>
/// A host subscribes with <c>AddMeter(ServiceNowTelemetry.METER_NAME)</c>. The instance, the table, the record id and the
/// address are never tags.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class ServiceNowTelemetry
{
	/// <summary>The name of the meter.</summary>
	public const string METER_NAME = "GoldBull.ServiceNow";

	/// <summary>The version of the meter.</summary>
	public const string VERSION = "V1";

	/// <summary>The counter of the API calls, one per call whatever it retried, tagged with <see cref="TAG_METHOD"/> and <see cref="TAG_OUTCOME"/>.</summary>
	public const string API_REQUESTS = "servicenow.api.requests";

	/// <summary>The counter of the retries, tagged with <see cref="TAG_METHOD"/>.</summary>
	public const string API_RETRIES = "servicenow.api.retries";

	/// <summary>The histogram of the duration of a call in milliseconds, its retries included, tagged like <see cref="API_REQUESTS"/>.</summary>
	public const string API_DURATION = "servicenow.api.duration";

	/// <summary>The tag of the client method, or <c>other</c> for a request that no client method made.</summary>
	public const string TAG_METHOD = "servicenow.method";

	/// <summary>
	/// The tag of the outcome: <c>success</c>, <c>client_error</c> (a 4xx status), <c>server_error</c> (a 5xx status),
	/// <c>transport_error</c> (no response) or <c>cancelled</c> (the caller or <see cref="HttpClient.Timeout"/> ended the call).
	/// </summary>
	public const string TAG_OUTCOME = "servicenow.outcome";

	// The methods of the client interfaces; anything else a request names is not a tag value.
	private static readonly FrozenSet<string> _methods = FrozenSet.Create(
		StringComparer.Ordinal,
		"GetAsync", "CreateAsync", "UpdateAsync", "ReplaceAsync", "DeleteAsync", "PostAsync", "UploadAttachmentAsync", "CreateAttachmentFileAsync");

	// Not disposed: it lives as long as the process.
	private static readonly Meter _meter = new(METER_NAME, VERSION);
	private static readonly Counter<long> _requests = _meter.CreateCounter<long>(API_REQUESTS, description: "ServiceNow API calls.");
	private static readonly Counter<long> _retries = _meter.CreateCounter<long>(API_RETRIES, description: "Retries of ServiceNow API calls.");
	private static readonly Histogram<double> _duration = _meter.CreateHistogram<double>(API_DURATION, "ms", "Duration of a ServiceNow API call.");

	internal static void Called(HttpRequestMessage request, string outcome, TimeSpan elapsed)
	{
		KeyValuePair<string, object?> method = new(TAG_METHOD, MethodOf(request));
		KeyValuePair<string, object?> result = new(TAG_OUTCOME, outcome);
		_requests.Add(1, method, result);
		_duration.Record(elapsed.TotalMilliseconds, method, result);
	}

	internal static void Retried(HttpRequestMessage? request) => _retries.Add(1, new KeyValuePair<string, object?>(TAG_METHOD, MethodOf(request)));

	private static string MethodOf(HttpRequestMessage? request)
		=> request is not null && request.Options.TryGetValue(new HttpRequestOptionsKey<string>(HttpRequestMessageOptions.MethodName), out string? name)
			&& name is not null && _methods.Contains(name)
			? name
			: "other";
}
