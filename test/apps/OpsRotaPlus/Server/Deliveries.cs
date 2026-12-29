// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>Invented deliveries of the three kinds of sender the sample settings describe, sent as those senders send them.</summary>
internal static class Deliveries
{
	public static string Alertmanager(string groupKey, string status = "firing", string startsAt = "2026-03-01T10:00:00Z") => $$"""
		{
			"version": "4", "groupKey": "{{groupKey}}", "truncatedAlerts": 0, "status": "{{status}}", "receiver": "oncall",
			"groupLabels": { "alertname": "DiskFull" }, "commonLabels": { "alertname": "DiskFull", "severity": "critical" },
			"commonAnnotations": { "summary": "A disk is full" }, "externalURL": "http://alertmanager.example.test",
			"alerts": [ { "status": "{{status}}", "labels": { "alertname": "DiskFull", "severity": "critical" },
				"annotations": { "summary": "A disk is full" }, "startsAt": "{{startsAt}}", "endsAt": "0001-01-01T00:00:00Z",
				"generatorURL": "http://prometheus.example.test/graph", "fingerprint": "1111111111111111" } ]
		}
		""";

	// Grafana sends the envelope of Alertmanager with version "1".
	public static string Grafana(string groupKey, string status = "firing") =>
		Alertmanager(groupKey, status).Replace("\"version\": \"4\"", "\"version\": \"1\"", StringComparison.Ordinal);

	public static string Generic(string key) => $$"""
		{ "id": "{{key}}", "state": "open", "tags": { "service": "backup", "severity": "high" }, "details": { "summary": "Backup failed" } }
		""";

	public static HttpRequestMessage Bearer(string hook, string body, string? token)
	{
		HttpRequestMessage request = Post(hook, body);
		if (token is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		}

		return request;
	}

	public static HttpRequestMessage Signed(string hook, string body, string secret, string signatureHeader, string timestampHeader, char separator, DateTimeOffset? at = null)
	{
		string timestamp = (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
		byte[] signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + separator + body));
		HttpRequestMessage request = Post(hook, body);
		request.Headers.Add(signatureHeader, Convert.ToHexStringLower(signature));
		request.Headers.Add(timestampHeader, timestamp);
		return request;
	}

	private static HttpRequestMessage Post(string hook, string body) => new(HttpMethod.Post, new Uri($"/v1/api/default/webhooks/{hook}", UriKind.Relative))
	{
		Content = new StringContent(body, Encoding.UTF8, "application/json"),
	};
}
