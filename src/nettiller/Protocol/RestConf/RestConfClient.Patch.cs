// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Xml.Linq;

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

internal sealed partial class RestConfClient
{
	// The patch-id of a request that names none. It only relates the status to the patch of the same exchange, and a fixed one keeps a recorded exchange repeatable.
	private const string PATCH_ID = "patch";

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchEditsAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		PatchEditsAsync(To(target), request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchEditsAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) =>
		PatchEditsAsync(To(lease), request, cancellationToken);

	private async Task<RestConfResponse> PatchEditsAsync(Destination destination, RestConfRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The list belongs to the caller: what the policy judges is what is sent.
		RestConfRequest copy = WithHintedEncoding(destination, request with { Edits = [.. request.Edits ?? []] });
		RestConfOptions options = Options;
		RestConfSecretLists lists = Lists;
		DeviceOperationSpec spec = RestConfOperations.Edits(copy, options, Redactor, lists);
		RestConfEncoding encoding = copy.Encoding ?? copy.Edits.Select(static edit => edit.Value).FirstOrDefault(static value => value is not null)?.Encoding ?? options.PreferredEncoding;
		ReadOnlyMemory<byte> body = RestConfYangPatch.Build(copy.PatchId ?? PATCH_ID, copy.Comment, encoding, copy.Path, copy.Edits);
		Dictionary<string, string> headers = Headers(copy, encoding, body: null);
		headers["Content-Type"] = RestConfMediaTypes.PatchFor(encoding);
		string[] ids = [.. copy.Edits.Select(static edit => edit.EditId)];

		return await SendOnceAsync(
			destination,
			spec,
			HttpMethod.Patch,
			copy.Datastore,
			connection => Resource(connection, copy, HttpMethod.Patch),
			headers,
			body,
			(answer, mask) => Patched(answer, options, ids, mask),
			lists,
			PathSecrets(lists, copy),
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task<RestConfResponse> InvokeOperationAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) =>
		InvokeOperationAsync(To(target), request, cancellationToken);

	/// <inheritdoc/>
	public Task<RestConfResponse> InvokeOperationAsync(DeviceEndpointLease lease, RestConfRequest request, CancellationToken cancellationToken = default) =>
		InvokeOperationAsync(To(lease), request, cancellationToken);

	private async Task<RestConfResponse> InvokeOperationAsync(Destination destination, RestConfRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		request = WithHintedEncoding(destination, request);

		RestConfOptions options = Options;
		RestConfSecretLists lists = Lists;
		DeviceOperationSpec spec = RestConfOperations.Invoke(request, options, Redactor, lists);
		ReadOnlyMemory<byte> body = ReadOnlyMemory<byte>.Empty;
		if (request.Body is { } input)
		{
			body = RestConfPayloadCodec.Encode(input, RestConfOptions.MAX_RESPONSE_BYTES_CEILING);
			RequireInput(request.Path, input);
		}

		return await SendOnceAsync(
			destination,
			spec,
			HttpMethod.Post,
			datastore: null,
			connection => $"{connection.RootPath.TrimEnd('/')}/operations/{request.Path}",
			Headers(request, request.Body?.Encoding ?? request.Encoding ?? options.PreferredEncoding, request.Body),
			body,
			(answer, mask) => Invoked(answer, options, mask),
			lists,
			PathSecrets(lists, request),
			cancellationToken).ConfigureAwait(false);
	}

	// The output is the point of an operation, so one that cannot be read fails the call, with a device that may have changed.
	private static RestConfResponse Invoked(RestConfMessage answer, RestConfOptions options, Func<string, string?>? mask)
	{
		if (answer.StatusCode is < 200 or >= 300)
		{
			throw RestConfErrorMapper.Map(answer, "operation", mask, invoke: true);
		}

		return answer.BodyFailure is { } failure
			? throw failure
			: Response(answer, found: true, answer.Body.Length > 0 ? Payload(answer, options) : null);
	}

	// RFC 8040 section 3.6.1: the body is the input node of the module of the operation.
	private static void RequireInput(string operation, RestConfPayload body)
	{
		bool input;
		if (body.Encoding == RestConfEncoding.Xml)
		{
			// The namespace of a module cannot be told from its name.
			input = RestConfPayloadCodec.ParseXml(body).Name.LocalName == "input";
		}
		else
		{
			using JsonDocument document = RestConfPayloadCodec.ParseJson(body);
			string name = $"{operation[..operation.IndexOf(':', StringComparison.Ordinal)]}:input";
			input = document.RootElement.EnumerateObject().Select(static member => member.Name).SequenceEqual([name], StringComparer.Ordinal);
		}

		if (!input)
		{
			throw new ArgumentException("The body of an operation is its input node: module:input in JSON and input in XML.");
		}
	}

	// RFC 8072 sections 2.3, 2.6 and 2.7: an error is a status, or else only its HTTP status. A 2xx without a status that can be read is a patch that was applied.
	private static RestConfResponse Patched(RestConfMessage answer, RestConfOptions options, string[] editIds, Func<string, string?>? mask)
	{
		bool success = answer.StatusCode is >= 200 and < 300;
		RestConfPayload? payload = null;
		RestConfPatchStatus? status = null;
		try
		{
			if (answer.Body.Length > 0)
			{
				payload = Payload(answer, options);
				status = RestConfYangPatch.ParseStatus(payload, editIds);
			}
		}
		catch (DeviceProtocolException)
		{
			// The HTTP status says what the body cannot.
		}

		if (status is null)
		{
			return success ? Response(answer, found: true, payload) : throw RestConfErrorMapper.Map(answer, "YANG Patch", mask);
		}

		if (status.Ok && success)
		{
			return Response(answer, found: true, payload) with { EditStatuses = status.Edits };
		}

		if (status.Ok)
		{
			throw RestConfErrorMapper.Map(answer, "YANG Patch", mask);
		}

		// A status that stands for more than a refused patch, such as a busy device or a failed server, is that failure; the tags of the status tell them apart.
		string[] tags = [.. status.GlobalTags.Concat(status.Edits.Where(static edit => !edit.Succeeded).SelectMany(static edit => edit.ErrorTags))];
		if (!success)
		{
			NetTillerException failure = RestConfErrorMapper.Map(answer, "YANG Patch", mask, statusTags: tags);
			if (failure is not DeviceConfigException)
			{
				throw failure;
			}
		}

		IEnumerable<string> failures = status.GlobalTags
			.Concat(status.Edits.Where(static edit => !edit.Succeeded).Select(static edit => $"{edit.EditId} ({string.Join(", ", edit.ErrorTags)})"));

		// RFC 8072 section 3: a patch that fails applies nothing. A status in a success proves less.
		throw new RestConfPatchException($"The device refused the YANG Patch: {string.Join("; ", failures.Take(8))}.")
		{
			EditStatuses = status.Edits,
			DeviceStateImpact = answer.StatusCode is >= 400 and < 500 && !RestConfErrorMapper.MayHaveApplied(tags) ? DeviceStateImpact.None : DeviceStateImpact.Unknown,
		};
	}
}
