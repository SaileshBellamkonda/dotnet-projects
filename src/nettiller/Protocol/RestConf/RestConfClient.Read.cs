// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

internal sealed partial class RestConfClient
{
	/// <inheritdoc/>
	public async Task<RestConfResponse> GetAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(request);

		RestConfOptions options = Options;
		DeviceOperationOutcome<RestConfResponse> outcome = await Runner.RunAsync(
			CreateEndpointRequest(target),
			RestConfOperations.Get(request, options, Redactor),
			(scope, token) => new ValueTask<RestConfResponse>(ReadAsync(scope.Connection<RestConfConnection>(), request, options, token)),
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}

	// RFC 8040 section 4.3. A body is whole or the read fails: structured data is never cut.
	private static async Task<RestConfResponse> ReadAsync(RestConfConnection connection, RestConfRequest request, RestConfOptions options, CancellationToken cancellationToken)
	{
		string resource = RestConfResourcePath.Under(connection.RootPath, request.Datastore, request.Path)
			+ request.Query?.ToQueryString(HttpMethod.Get, request.Path.Length == 0);
		List<(string Name, string Value)> headers = [("Accept", RestConfMediaTypes.Accept(request.Encoding ?? options.PreferredEncoding))];
		if (request.IfMatch is { } tag)
		{
			headers.Add(("If-Match", tag));
		}

		if (request.IfUnmodifiedSince is { } since)
		{
			headers.Add(("If-Unmodified-Since", since.ToString("r", CultureInfo.InvariantCulture)));
		}

		RestConfMessage answer = await connection.SendAsync(HttpMethod.Get, resource, RestConfMessage.HeadersOf([.. headers]), ReadOnlyMemory<byte>.Empty, cancellationToken).ConfigureAwait(false);

		return answer.StatusCode switch
		{
			200 => Response(answer, found: true, RestConfPayloadCodec.Decode(answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), options.MaxResponseBytes)),
			204 => Response(answer, found: true, payload: null),
			404 => Response(answer, found: false, payload: null),
			_ => throw new DeviceProtocolException(string.Create(CultureInfo.InvariantCulture, $"The device answered the read with status {answer.StatusCode}.")),
		};
	}

	private static RestConfResponse Response(RestConfMessage answer, bool found, RestConfPayload? payload) => new()
	{
		StatusCode = answer.StatusCode,
		Found = found,
		Payload = payload,
		ETag = answer.Headers.GetValueOrDefault("ETag"),
		LastModified = DateTimeOffset.TryParse(answer.Headers.GetValueOrDefault("Last-Modified"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset modified) ? modified : null,
		Location = answer.Headers.GetValueOrDefault("Location"),
	};
}
