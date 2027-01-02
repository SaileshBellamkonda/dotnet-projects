// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace GoldBull.LogMgmt.ExportForwarder;

/// <summary>
/// Stands in for an OpenTelemetry Collector: takes OTLP log requests in JSON at <c>/v1/logs</c> with the expected
/// <c>Authorization</c> header, and keeps what arrives. It understands only what this sample needs.
/// </summary>
internal sealed class StandInCollector : IAsyncDisposable
{
	private readonly WebApplication _application;
	private readonly ConcurrentQueue<CollectedRecord> _records = new();

	private StandInCollector(WebApplication application) => _application = application;

	public Uri LogsAddress => new(LocalAddress.Of(_application), "v1/logs");

	public IReadOnlyCollection<CollectedRecord> Records => _records;

	public static async Task<StandInCollector> StartAsync(string authorization, CancellationToken cancellationToken)
	{
		WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
		builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		StandInCollector collector = new(builder.Build());
		collector._application.MapPost("/v1/logs", async (HttpRequest request, CancellationToken aborted) =>
		{
			if (request.Headers.Authorization != authorization)
			{
				return Results.Unauthorized();
			}

			using JsonDocument body = await JsonDocument.ParseAsync(request.Body, cancellationToken: aborted).ConfigureAwait(false);
			collector.Keep(body.RootElement);

			// An empty ExportLogsServiceResponse: everything was accepted.
			return Results.Text("{}", "application/json");
		});
		await collector._application.StartAsync(cancellationToken).ConfigureAwait(false);

		return collector;
	}

	public ValueTask DisposeAsync() => _application.DisposeAsync();

	private void Keep(JsonElement request)
	{
		foreach (JsonElement record in request.GetProperty("resourceLogs").EnumerateArray()
			.SelectMany(static resource => resource.GetProperty("scopeLogs").EnumerateArray())
			.SelectMany(static scope => scope.GetProperty("logRecords").EnumerateArray()))
		{
			Dictionary<string, string> attributes = record.GetProperty("attributes").EnumerateArray().ToDictionary(
				static attribute => attribute.GetProperty("key").GetString()!,
				static attribute => attribute.GetProperty("value").TryGetProperty("stringValue", out JsonElement value)
					? value.GetString()!
					: attribute.GetProperty("value").GetRawText(),
				StringComparer.Ordinal);
			_records.Enqueue(new CollectedRecord(record.GetProperty("body").GetProperty("stringValue").GetString()!, attributes));
		}
	}
}

/// <summary>One log record as the collector received it.</summary>
internal sealed record CollectedRecord(string Body, IReadOnlyDictionary<string, string> Attributes);
