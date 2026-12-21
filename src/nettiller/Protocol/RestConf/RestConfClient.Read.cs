// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------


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

		(DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<RestConfResponse>> work) = PrepareGet(request);
		DeviceOperationOutcome<RestConfResponse> outcome = await RunAsync(destination, spec, work, cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}

	/// <summary>Describes a read and makes its work, which a runner runs for an endpoint of the caller's choosing.</summary>
	/// <param name="request">What to ask for.</param>
	/// <returns>The description and the work that <see cref="GetAsync(DeviceTarget, RestConfRequest, CancellationToken)"/> hands to the operation runner.</returns>
	internal (DeviceOperationSpec Spec, Func<DeviceOperationScope, CancellationToken, ValueTask<RestConfResponse>> Work) PrepareGet(RestConfRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		RestConfOptions options = Options;
		RestConfSecretLists lists = Lists;
		return (
			RestConfOperations.Get(request, options, Redactor, lists),
			(scope, token) =>
			{
				RestConfConnection connection = scope.Connection<RestConfConnection>();
				return new ValueTask<RestConfResponse>(ReadAsync(connection, request, options, RecorderOf(scope, connection, lists, PathSecrets(lists, request)), token));
			}
		);
	}

	// RFC 8040 section 4.3. A body is whole or the read fails: structured data is never cut.
	private static async Task<RestConfResponse> ReadAsync(
		RestConfConnection connection, RestConfRequest request, RestConfOptions options, RestConfTranscriptRecorder recorder, CancellationToken cancellationToken)
	{
		await RequireDatastoreAsync(connection, request.Datastore, options, recorder, cancellationToken).ConfigureAwait(false);

		RestConfMessage answer = await connection.SendAsync(
			HttpMethod.Get,
			Resource(connection, request, HttpMethod.Get),
			Headers(request, request.Encoding ?? options.PreferredEncoding, body: null),
			ReadOnlyMemory<byte>.Empty,
			cancellationToken,
			recorder).ConfigureAwait(false);

		return answer.StatusCode switch
		{
			200 => Response(answer, found: true, RestConfPayloadCodec.Decode(answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), options.MaxResponseBytes)),
			204 => Response(answer, found: true, payload: null),
			404 => Response(answer, found: false, payload: null),
			_ => throw RestConfErrorMapper.Map(answer, "read", connection.MaskWith(() => recorder.RequestSecrets(ReadOnlyMemory<byte>.Empty, contentType: null))),
		};
	}

}
