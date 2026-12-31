// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace GoldBull.LogMgmt.Api.Export;

/// <summary>
/// Sends batches with OTLP over HTTP in JSON. Responses 408, 429, 502, 503 and 504 and failed connections are retried;
/// every other answer than 200 fails the batch. A partial success is never sent again, as the protocol requires.
/// </summary>
internal sealed class OtlpLogExporter(IHttpClientFactory clients, LogExportOptions options, TimeProvider timeProvider) : ILogExporter
{
	/// <summary>The name of the HTTP client, which follows no redirect and logs nothing.</summary>
	internal const string HTTP_CLIENT = "GoldBull.LogMgmt.Export";

	internal const int MAXIMUM_ENTRIES = 500;

	internal const int MAXIMUM_BYTES = 1024 * 1024;

	private const int MAXIMUM_ATTEMPTS = 4;

	private const int MAXIMUM_RESPONSE_BYTES = 4 * 1024 * 1024;

	private const int MAXIMUM_MESSAGE_LENGTH = 500;

	private const string NOT_OTLP = "The answer of the receiver is not an OTLP response.";

	// A receiver that asks for a longer pause gets the batch with a later call.
	private static readonly TimeSpan s_longestPause = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public bool HasDestination(string destination) => options.Destinations.ContainsKey(destination);

	/// <inheritdoc/>
	public async Task<LogExportSendResult> SendAsync(string destination, IReadOnlyList<LogExportEntry> entries, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentNullException.ThrowIfNull(entries);
		LogExportDestination target = options.Destinations[destination];

		using MemoryStream body = new();
		body.Write(OtlpMapper.Head);
		List<Guid> tooLarge = [];
		int consumed = 0;
		int sent = 0;
		int first = 0;
		for (; consumed < entries.Count && sent < MAXIMUM_ENTRIES; consumed++)
		{
			byte[] record = OtlpMapper.Record(entries[consumed]);
			if (OtlpMapper.Head.Length + record.Length + OtlpMapper.Tail.Length > MAXIMUM_BYTES)
			{
				tooLarge.Add(entries[consumed].Record.Id);
				continue;
			}

			if (body.Length + (sent > 0 ? 1 : 0) + record.Length + OtlpMapper.Tail.Length > MAXIMUM_BYTES)
			{
				break;
			}

			if (sent++ == 0)
			{
				first = consumed;
			}
			else
			{
				body.WriteByte((byte)',');
			}

			body.Write(record);
		}

		LogExportSendResult result = new() { Consumed = consumed, Sent = sent, FirstSent = first, TooLarge = tooLarge };
		if (sent == 0)
		{
			return result;
		}

		body.Write(OtlpMapper.Tail);
		OtlpPartialSuccess? partial = await PostAsync(target, body.ToArray(), cancellationToken).ConfigureAwait(false);

		return partial is null
			? result
			: result with
			{
				Rejected = Math.Clamp(partial.RejectedLogRecords, 0, sent),
				Message = string.IsNullOrEmpty(partial.ErrorMessage)
					? null
					: partial.ErrorMessage[..Math.Min(partial.ErrorMessage.Length, MAXIMUM_MESSAGE_LENGTH)],
			};
	}

	private async Task<OtlpPartialSuccess?> PostAsync(LogExportDestination target, byte[] body, CancellationToken cancellationToken)
	{
		using HttpClient client = clients.CreateClient(HTTP_CLIENT);
		client.Timeout = options.RequestTimeout;
		for (int attempt = 1; ; attempt++)
		{
			TimeSpan? requested = null;
			string failure;
			try
			{
				using HttpRequestMessage request = new(HttpMethod.Post, target.Url);
				request.Content = new ByteArrayContent(body);
				request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
				foreach ((string name, string value) in target.Headers)
				{
					_ = request.Headers.TryAddWithoutValidation(name, value);
				}

				using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
				if (response.StatusCode == HttpStatusCode.OK)
				{
					return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
				}

				failure = string.Create(CultureInfo.InvariantCulture, $"The receiver answered {(int)response.StatusCode}.");
				if (response.StatusCode is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
					or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout))
				{
					throw new LogExportException(failure);
				}

				requested = response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date - timeProvider.GetUtcNow());
			}
			catch (HttpRequestException)
			{
				failure = "The receiver could not be reached.";
			}
			catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				failure = "The receiver did not answer in time.";
			}

			// 1, 2 and 4 seconds with up to half again as jitter, unless the receiver says how long.
			TimeSpan pause = requested is { } asked
				? TimeSpan.FromTicks(Math.Max(0, asked.Ticks))
				: TimeSpan.FromSeconds((1 << (attempt - 1)) * (1 + (RandomNumberGenerator.GetInt32(500) / 1000.0)));
			if (attempt == MAXIMUM_ATTEMPTS || pause > s_longestPause)
			{
				throw new LogExportException(failure);
			}

			await Task.Delay(pause, timeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	// An answer that is not an OTLP one does not count as accepted: a wrong address would otherwise take everything. So it
	// must be JSON by its content type, also when empty, and an object without members or with a partial success.
	private static async Task<OtlpPartialSuccess?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
		{
			throw new LogExportException(NOT_OTLP);
		}

		byte[] buffer = new byte[8192];
		using MemoryStream content = new();
		Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (stream.ConfigureAwait(false))
		{
			int read;
			while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				if (content.Length + read > MAXIMUM_RESPONSE_BYTES)
				{
					throw new LogExportException("The answer of the receiver is too large.");
				}

				await content.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}
		}

		if (content.Length == 0)
		{
			return null;
		}

		try
		{
			OtlpLogsResponse? answer = JsonSerializer.Deserialize(content.ToArray(), OtlpJsonContext.Default.OtlpLogsResponse);

			return answer is null || (answer.PartialSuccess is null && answer.Others is { Count: > 0 })
				? throw new LogExportException(NOT_OTLP)
				: answer.PartialSuccess;
		}
		catch (JsonException)
		{
			throw new LogExportException(NOT_OTLP);
		}
	}
}
