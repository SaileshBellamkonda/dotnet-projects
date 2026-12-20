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
	public Task<RestConfResponse> PutAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(target), request, HttpMethod.Put, RestConfOperations.Put, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PutAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(lease), request, HttpMethod.Put, RestConfOperations.Put, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(target), request, HttpMethod.Patch, RestConfOperations.Patch, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(lease), request, HttpMethod.Patch, RestConfOperations.Patch, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PostAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(target), request, HttpMethod.Post, RestConfOperations.Post, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PostAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(lease), request, HttpMethod.Post, RestConfOperations.Post, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> DeleteAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(target), request, HttpMethod.Delete, RestConfOperations.Delete, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> DeleteAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(To(lease), request, HttpMethod.Delete, RestConfOperations.Delete, cancellationToken);

	// One governed operation and one request: a write is never repeated.
	private async Task<RestConfResponse> WriteAsync(
		Destination destination,
		RestConfRequest request,
		HttpMethod method,
		Func<RestConfRequest, RestConfOptions, IPayloadRedactor, RestConfSecretLists, DeviceOperationSpec> describe,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		request = WithHintedEncoding(destination, request);

		RestConfOptions options = Options;
		RestConfSecretLists lists = Lists;
		DeviceOperationSpec spec = describe(request, options, Redactor, lists);

		// A body that the device could not read is refused before anything is connected.
		RestConfPayload? payload = method == HttpMethod.Delete
			? null
			: request.Body ?? throw new ArgumentException("The method sends a body, and the request has none.", nameof(request));
		ReadOnlyMemory<byte> body = payload is null ? ReadOnlyMemory<byte>.Empty : RestConfPayloadCodec.Encode(payload, RestConfOptions.MAX_RESPONSE_BYTES_CEILING);

		return await SendOnceAsync(
			destination,
			spec,
			method,
			request.Datastore,
			connection => Resource(connection, request, method),
			Headers(request, payload?.Encoding ?? request.Encoding ?? options.PreferredEncoding, payload),
			body,
			(answer, mask) => Changed(method.Method, answer, options, mask),
			lists,
			PathSecrets(lists, request),
			cancellationToken).ConfigureAwait(false);
	}

	// Runs the operation of a request that is sent once. A spec that is not a read marks the point of no return.
	private async Task<RestConfResponse> SendOnceAsync(
		Destination destination,
		DeviceOperationSpec spec,
		HttpMethod method,
		string? datastore,
		Func<RestConfConnection, string> resource,
		IReadOnlyDictionary<string, string> headers,
		ReadOnlyMemory<byte> body,
		Func<RestConfMessage, Func<string, string?>?, RestConfResponse> answered,
		RestConfSecretLists lists,
		IReadOnlyList<string> pathSecrets,
		CancellationToken cancellationToken)
	{
		DeviceOperationOutcome<RestConfResponse> outcome = await RunAsync(
			destination,
			spec,
			async (scope, token) =>
			{
				RestConfConnection connection = scope.Connection<RestConfConnection>();
				RestConfTranscriptRecorder recorder = RecorderOf(scope, connection, lists, pathSecrets);
				string path = resource(connection);
				await RequireDatastoreAsync(connection, datastore, Options, recorder, token).ConfigureAwait(false);

				// The point of no return: what fails from here on may have changed the device.
				if (spec.Access != DeviceOperationAccess.Read)
				{
					scope.NoteWriteSent();
				}

				RestConfMessage answer = await connection.SendAsync(method, path, headers, body, token, recorder).ConfigureAwait(false);
				return answered(answer, connection.MaskWith(() => recorder.RequestSecrets(body, headers.GetValueOrDefault("Content-Type"))));
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}

	// RFC 9110 section 15.3: a 2xx says that the request was carried out, so a write is done whichever 2xx it is and whatever its body holds.
	private static RestConfResponse Changed(string what, RestConfMessage answer, RestConfOptions options, Func<string, string?>? mask)
	{
		if (answer.StatusCode is < 200 or >= 300)
		{
			throw RestConfErrorMapper.Map(answer, what, mask);
		}

		RestConfPayload? payload = null;
		if (answer.Body.Length > 0)
		{
			try
			{
				payload = Payload(answer, options);
			}
			catch (DeviceProtocolException)
			{
				// The change is made; an unreadable body is left out.
			}
		}

		return Response(answer, found: true, payload);
	}

	private static RestConfPayload Payload(RestConfMessage answer, RestConfOptions options) =>
		RestConfPayloadCodec.Decode(answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), options.MaxResponseBytes);
}
