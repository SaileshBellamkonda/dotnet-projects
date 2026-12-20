// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

internal sealed partial class RestConfClient
{
	/// <inheritdoc/>
	public Task<RestConfResponse> GetAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		GetAsync(To(target), request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> GetAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) =>
		GetAsync(To(lease), request, cancellationToken);

	private async Task<RestConfResponse> GetAsync(Destination destination, RestConfRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		request = WithHintedEncoding(destination, request);

		RestConfOptions options = Options;
		DeviceOperationOutcome<RestConfResponse> outcome = await RunAsync(
			destination,
			RestConfOperations.Get(request, options, Redactor),
			(scope, token) => new ValueTask<RestConfResponse>(ReadAsync(scope.Connection<RestConfConnection>(), request, options, token)),
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}

	// RFC 8040 section 4.3. A body is whole or the read fails: structured data is never cut.
	private static async Task<RestConfResponse> ReadAsync(RestConfConnection connection, RestConfRequest request, RestConfOptions options, CancellationToken cancellationToken)
	{
		await RequireDatastoreAsync(connection, request.Datastore, options, cancellationToken).ConfigureAwait(false);

		RestConfMessage answer = await connection.SendAsync(
			HttpMethod.Get,
			Resource(connection, request, HttpMethod.Get),
			Headers(request, request.Encoding ?? options.PreferredEncoding, body: null),
			ReadOnlyMemory<byte>.Empty,
			cancellationToken).ConfigureAwait(false);

		return answer.StatusCode switch
		{
			200 => Response(answer, found: true, RestConfPayloadCodec.Decode(answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), options.MaxResponseBytes)),
			204 => Response(answer, found: true, payload: null),
			404 => Response(answer, found: false, payload: null),
			_ => throw new DeviceProtocolException(string.Create(CultureInfo.InvariantCulture, $"The device answered the read with status {answer.StatusCode}.")),
		};
	}

}
