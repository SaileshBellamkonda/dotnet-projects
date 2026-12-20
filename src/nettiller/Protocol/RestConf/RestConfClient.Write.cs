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
	public Task<RestConfResponse> PutAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(target, request, HttpMethod.Put, RestConfOperations.Put, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(target, request, HttpMethod.Patch, RestConfOperations.Patch, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PostAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(target, request, HttpMethod.Post, RestConfOperations.Post, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> DeleteAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		WriteAsync(target, request, HttpMethod.Delete, RestConfOperations.Delete, cancellationToken);

	// One governed operation and one request: a write is never repeated.
	private async Task<RestConfResponse> WriteAsync(
		DeviceTarget target,
		RestConfRequest request,
		HttpMethod method,
		Func<RestConfRequest, RestConfOptions, IPayloadRedactor, DeviceOperationSpec> describe,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(request);

		RestConfOptions options = Options;
		DeviceOperationSpec spec = describe(request, options, Redactor);

		// A body that the device could not read is refused before anything is connected.
		RestConfPayload? payload = method == HttpMethod.Delete
			? null
			: request.Body ?? throw new ArgumentException("The method sends a body, and the request has none.", nameof(request));
		ReadOnlyMemory<byte> body = payload is null ? ReadOnlyMemory<byte>.Empty : RestConfPayloadCodec.Encode(payload, RestConfOptions.MAX_RESPONSE_BYTES_CEILING);

		DeviceOperationOutcome<RestConfResponse> outcome = await Runner.RunAsync(
			CreateEndpointRequest(target),
			spec,
			async (scope, token) =>
			{
				RestConfConnection connection = scope.Connection<RestConfConnection>();
				string resource = Resource(connection, request, method);
				IReadOnlyDictionary<string, string> headers = Headers(request, payload?.Encoding ?? request.Encoding ?? options.PreferredEncoding, payload);

				// The point of no return: what fails from here on may have changed the device.
				scope.NoteWriteSent();
				RestConfMessage answer = await connection.SendAsync(method, resource, headers, body, token).ConfigureAwait(false);
				return Written(method, answer, options);
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}

	// RFC 8040 sections 4.4.1, 4.5, 4.6.1 and 4.7: the statuses of success of each method, and 409 and 412 as the device refusing the write.
	private static RestConfResponse Written(HttpMethod method, RestConfMessage answer, RestConfOptions options)
	{
		int status = answer.StatusCode;
		bool done = status switch
		{
			200 => method == HttpMethod.Patch,
			201 => method == HttpMethod.Put || method == HttpMethod.Post,
			204 => method != HttpMethod.Post,
			_ => false,
		};
		if (done)
		{
			return Response(answer, found: true, status == 200 && answer.Body.Length > 0
				? RestConfPayloadCodec.Decode(answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), options.MaxResponseBytes)
				: null);
		}

		string message = string.Create(CultureInfo.InvariantCulture, $"The device answered the {method.Method} with status {status}.");
		throw status is 409 or 412 ? new DeviceConfigException(message) : new DeviceProtocolException(message);
	}
}
