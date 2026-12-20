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

		return await SendOnceAsync(
			target,
			spec,
			method,
			connection => Resource(connection, request, method),
			Headers(request, payload?.Encoding ?? request.Encoding ?? options.PreferredEncoding, payload),
			body,
			answer => Answered(method.Method, answer, options, Succeeds(method, answer.StatusCode)),
			cancellationToken).ConfigureAwait(false);
	}

	// Runs the operation of a request that is sent once. A spec that is not a read marks the point of no return.
	private async Task<RestConfResponse> SendOnceAsync(
		DeviceTarget target,
		DeviceOperationSpec spec,
		HttpMethod method,
		Func<RestConfConnection, string> resource,
		IReadOnlyDictionary<string, string> headers,
		ReadOnlyMemory<byte> body,
		Func<RestConfMessage, RestConfResponse> answered,
		CancellationToken cancellationToken)
	{
		DeviceOperationOutcome<RestConfResponse> outcome = await Runner.RunAsync(
			CreateEndpointRequest(target),
			spec,
			async (scope, token) =>
			{
				RestConfConnection connection = scope.Connection<RestConfConnection>();
				string path = resource(connection);

				// The point of no return: what fails from here on may have changed the device.
				if (spec.Access != DeviceOperationAccess.Read)
				{
					scope.NoteWriteSent();
				}

				return answered(await connection.SendAsync(method, path, headers, body, token).ConfigureAwait(false));
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}

	// RFC 8040 sections 4.4.1, 4.5, 4.6.1 and 4.7: the statuses of success of each method.
	private static bool Succeeds(HttpMethod method, int status) => status switch
	{
		200 => method == HttpMethod.Patch,
		201 => method == HttpMethod.Put || method == HttpMethod.Post,
		204 => method != HttpMethod.Post,
		_ => false,
	};

	// The answer of a success, with the data of a 200, or the failure of the status.
	private static RestConfResponse Answered(string what, RestConfMessage answer, RestConfOptions options, bool succeeded) => succeeded
		? Response(answer, found: true, answer.StatusCode == 200 && answer.Body.Length > 0
			? RestConfPayloadCodec.Decode(answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), options.MaxResponseBytes)
			: null)
		: throw Refusal(what, answer.StatusCode);

	// 409 and 412 are the device refusing the write.
	private static NetTillerException Refusal(string what, int status)
	{
		string message = string.Create(CultureInfo.InvariantCulture, $"The device answered the {what} with status {status}.");
		return status is 409 or 412 ? new DeviceConfigException(message) : new DeviceProtocolException(message);
	}
}
