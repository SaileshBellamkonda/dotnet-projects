// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// The implementation of <see cref="IRestConfActivities"/>.
/// </summary>
/// <remarks>
/// <para>
/// The activities are written against the facade of <c>NetTiller.DTFx.Activities</c> and the interface of the RESTCONF package alone. The target comes from the runner (which applies the host's policy on a connection override), a problem that the step finds itself
/// becomes a failure that the runner creates, and the work that reaches the device runs inside <see cref="DeviceActivityRunner.RunAsync"/>, which gives it the deadline, the failure mapping and the scrubbing of NetTiller. The activity holds no credential: the client of the credential
/// domain reads the account and the secrets from the options of the domain, and the request has no member that could carry one.
/// </para>
/// <para>
/// What the activities add to the client is small and is stated here. A request that the activity cannot use (no path, no body, a blank or too long body, an encoding that is not defined) is refused as <c>Unsupported</c> with a fixed text before the device is contacted, and so is a
/// request that the client refuses by raising an <see cref="ArgumentException"/>; no text of the request or of the exception is repeated. Data that comes back is scrubbed of the secrets of the domain and is returned whole or the step fails with
/// <c>OutputLimitExceeded</c>: a document is never cut. A delete that the device refuses is a success when the request ignores a missing resource and a read of the same path finds nothing. A failure of a POST or a PATCH after the request was sent,
/// whatever status the client turned it into (a busy device, a protocol error, a server error), and unless it proves that the device refused the request, is reported as <c>UnknownAfterChange</c>, which a retry policy does not repeat. A PUT and a DELETE keep the code
/// of the failure: a repeat of them leaves the same state. The Durable Task worker passes an activity no cancellation token, so the only bound on a run is the activity timeout of the credential domain (the body receives the token of that deadline), and an activity that outlives the lock of its work item is run again: the rules above are what makes that safe. Nothing here retries, reads before a write, or sends a second request that changes the device.
/// </para>
/// </remarks>
internal sealed class RestConfActivities : IRestConfActivities
{
	private const string PATH_REQUIRED = "The path is required; an empty path addresses the datastore.";

	private const string BODY_REQUIRED = "The body is required and must not be blank.";

	private const string BODY_TOO_LONG = "The body is longer than the 262,144 characters that an activity accepts.";

	private const string ENCODING_UNKNOWN = "The encoding is not one that the activity knows (Json or Xml).";

	private const string CLIENT_REFUSED = "The RESTCONF client refused the request: check the path, the body, the encoding and the entity tag.";

	private const string NOT_REPEATED = "The request may have reached the device and the failure does not say whether it applied the change, so the activity is not repeated blindly: read the device first.";

	private const string OUTPUT_TOO_LARGE = "The answer of the device is longer than the largest output that an activity returns (NetTillerActivityOptions.MaxOutputLength).";

	private static readonly DeviceActivityRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceActivityRunOptions _writes = new() { ChangesDevice = true };

	private readonly DeviceActivityContext _context;

	private readonly IRestConfClient _client;

	/// <summary>
	/// Initializes the activities of one credential domain.
	/// </summary>
	/// <param name="context">What the facade created the activities with: the runner that runs a body under the deadline, the failure mapping and the scrubbing of NetTiller.</param>
	/// <param name="client">The RESTCONF client of the same credential domain, which holds its account and secrets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="client"/> is <see langword="null"/>.</exception>
	internal RestConfActivities(DeviceActivityContext context, IRestConfClient client)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(client);

		_context = context;
		_client = client;
	}

	/// <inheritdoc/>
	public async Task<RestConfGetActivityResultV1> GetAsync(RestConfGetActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = RestConfActivityConstants.ACT_GET_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Require(runner, activity, target, request.Path, request.Encoding, body: null, bodyRequired: false);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				RestConfRequest sent = new() { Path = request.Path, Encoding = ToClient(request.Encoding), Datastore = request.Datastore };
				RestConfResponse response = await Guard(runner, activity, target, () => _client.GetAsync(target, sent, token)).ConfigureAwait(false);
				(string? body, RestConfActivityEncoding? encoding) = Bounded(runner, activity, target, response.Payload, deviceMayHaveChanged: false);
				return new RestConfGetActivityResultV1(response.StatusCode, response.Found, body, encoding, runner.Scrub(response.ETag));
			},
			_reads).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<RestConfPutActivityResultV1> PutAsync(RestConfPutActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = RestConfActivityConstants.ACT_PUT_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Require(runner, activity, target, request.Path, request.Encoding, request.Body, bodyRequired: true);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				RestConfResponse response = await Guard(runner, activity, target, () => _client.PutAsync(target, Write(request.Path, request.Body, request.Encoding, request.Datastore, request.IfMatch, request.DryRun), token)).ConfigureAwait(false);
				(string? body, RestConfActivityEncoding? encoding) = Bounded(runner, activity, target, response.Payload, deviceMayHaveChanged: true);
				return new RestConfPutActivityResultV1(response.StatusCode, Executed(response), runner.Scrub(response.ETag), Planned(runner, response)) { Body = body, Encoding = encoding };
			},
			_writes).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<RestConfPatchActivityResultV1> PatchAsync(RestConfPatchActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = RestConfActivityConstants.ACT_PATCH_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Require(runner, activity, target, request.Path, request.Encoding, request.Body, bodyRequired: true);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				RestConfResponse response = await Guard(runner, activity, target, () => _client.PatchAsync(target, Write(request.Path, request.Body, request.Encoding, request.Datastore, request.IfMatch, request.DryRun), token), unknownAfterFailure: true).ConfigureAwait(false);
				(string? body, RestConfActivityEncoding? encoding) = Bounded(runner, activity, target, response.Payload, deviceMayHaveChanged: true);
				return new RestConfPatchActivityResultV1(response.StatusCode, Executed(response), runner.Scrub(response.ETag), Planned(runner, response)) { Body = body, Encoding = encoding };
			},
			_writes).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<RestConfPostActivityResultV1> PostAsync(RestConfPostActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = RestConfActivityConstants.ACT_POST_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Require(runner, activity, target, request.Path, request.Encoding, request.Body, bodyRequired: true);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				RestConfResponse response = await Guard(runner, activity, target, () => _client.PostAsync(target, Write(request.Path, request.Body, request.Encoding, request.Datastore, request.IfMatch, request.DryRun), token), unknownAfterFailure: true).ConfigureAwait(false);
				(string? body, RestConfActivityEncoding? encoding) = Bounded(runner, activity, target, response.Payload, deviceMayHaveChanged: true);
				return new RestConfPostActivityResultV1(response.StatusCode, Executed(response), runner.Scrub(response.ETag), Planned(runner, response)) { Body = body, Encoding = encoding, Location = runner.Scrub(response.Location) };
			},
			_writes).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<RestConfDeleteActivityResultV1> DeleteAsync(RestConfDeleteActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = RestConfActivityConstants.ACT_DELETE_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Require(runner, activity, target, request.Path, request.Encoding, body: null, bodyRequired: false);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				RestConfRequest sent = new() { Path = request.Path, Encoding = ToClient(request.Encoding), Datastore = request.Datastore, IfMatch = request.IfMatch, DryRun = request.DryRun };
				try
				{
					RestConfResponse response = await Guard(runner, activity, target, () => _client.DeleteAsync(target, sent, token)).ConfigureAwait(false);
					return new RestConfDeleteActivityResultV1(response.StatusCode, Executed(response), Planned(runner, response));
				}
				catch (DeviceConfigException) when (request.IgnoreMissing)
				{
					// The status is not on the exception, so the refusal is told from a missing resource by reading the path: only a resource that the device confirms is missing turns it into a success.
					if (await IsMissingAsync(target, request, token).ConfigureAwait(false))
					{
						return new RestConfDeleteActivityResultV1(404, false) { AlreadyMissing = true };
					}

					throw;
				}
			},
			_writes).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<RestConfGetCapabilitiesActivityResultV1> GetCapabilitiesAsync(RestConfGetCapabilitiesActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = RestConfActivityConstants.ACT_GET_CAPABILITIES_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				RestConfCapabilities capabilities = await _client.GetCapabilitiesAsync(target, token).ConfigureAwait(false);
				return Capabilities(runner, activity, target, capabilities);
			},
			_reads).ConfigureAwait(false);
	}

	private static void Require(DeviceActivityRunner runner, string activity, DeviceTarget target, string? path, RestConfActivityEncoding? encoding, string? body, bool bodyRequired)
	{
		string? problem = path is null ? PATH_REQUIRED : null;
		problem ??= encoding is { } value && !Enum.IsDefined(value) ? ENCODING_UNKNOWN : null;
		if (problem is null && bodyRequired)
		{
			problem = string.IsNullOrWhiteSpace(body) ? BODY_REQUIRED : body.Length > RestConfActivityConstants.MAX_BODY_LENGTH ? BODY_TOO_LONG : null;
		}

		if (problem is not null)
		{
			throw runner.CreateFailure(activity, target, DeviceErrorCodes.UNSUPPORTED, problem, deviceMayHaveChanged: false);
		}
	}

	private static RestConfRequest Write(string path, string body, RestConfActivityEncoding encoding, string? datastore, string? ifMatch, bool dryRun)
	{
		RestConfEncoding wire = ToClient(encoding);
		return new() { Path = path, Encoding = wire, Datastore = datastore, IfMatch = ifMatch, DryRun = dryRun, Body = new RestConfPayload { Encoding = wire, Content = body } };
	}

	// The client validates before it connects and raises ArgumentException for what it cannot send; the exception is not one that NetTiller maps, so it would be reported as an unclassified, retriable failure.
	private static async Task<RestConfResponse> Guard(DeviceActivityRunner runner, string activity, DeviceTarget target, Func<Task<RestConfResponse>> call, bool unknownAfterFailure = false)
	{
		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (ArgumentException)
		{
			throw runner.CreateFailure(activity, target, DeviceErrorCodes.UNSUPPORTED, CLIENT_REFUSED, deviceMayHaveChanged: false);
		}
		catch (NetTillerException exception) when (unknownAfterFailure && exception.DeviceStateImpact != DeviceStateImpact.None && !KeepsItsAfterChangeCode(exception))
		{
			// The client types the failure of a request that was sent by the status (a 503 is a busy device, a 3xx a protocol error, a 5xx a plain failure), and a retry policy reads only the code. Whatever the type, a failure that does not prove that
			// the device refused the request leaves open that it applied the change, and a repeat of a POST would apply it twice, so the code is the one that is never repeated. A refusal that proves that nothing ran has the impact None and keeps its code.
			throw runner.CreateFailure(activity, target, DeviceErrorCodes.UNKNOWN_AFTER_CHANGE, NOT_REPEATED, deviceMayHaveChanged: true, exception);
		}
	}

	// A lost connection, a timeout or a lost prompt is left to the runner, whatever its flag: the runner of the client marks such a failure as not retriable once the write was sent, and the runner of the layer then derives the code of its own that is never repeated from
	// the type and that flag. The same failure before anything was sent (a check of the datastore that timed out) stays retriable and keeps its ordinary code, which is safe to repeat.
	private static bool KeepsItsAfterChangeCode(NetTillerException exception) => exception is DeviceConnectionException or DeviceReadTimeoutException or DeviceConnectTimeoutException or DevicePromptNotFoundException;

	private async Task<bool> IsMissingAsync(DeviceTarget target, RestConfDeleteActivityRequestV1 request, CancellationToken cancellationToken)
	{
		RestConfRequest read = new() { Path = request.Path, Encoding = ToClient(request.Encoding), Datastore = request.Datastore };
		try
		{
			RestConfResponse answer = await _client.GetAsync(target, read, cancellationToken).ConfigureAwait(false);
			return !answer.Found;
		}
		catch (Exception exception) when (exception is NetTillerException or ArgumentException)
		{
			// The read says nothing: the refusal of the delete stands.
			return false;
		}
	}

	private static bool Executed(RestConfResponse response) => response.StatusCode != 0;

	private static string? Planned(DeviceActivityRunner runner, RestConfResponse response) => runner.BoundOutput(response.PlannedText).Text;

	// Data is whole or the activity fails: a document that was cut is not valid data, so it is not returned.
	private static (string? Body, RestConfActivityEncoding? Encoding) Bounded(DeviceActivityRunner runner, string activity, DeviceTarget target, RestConfPayload? payload, bool deviceMayHaveChanged)
	{
		if (payload is null)
		{
			return (null, null);
		}

		(string? text, bool truncated) = runner.BoundOutput(payload.Content);
		return truncated
			? throw runner.CreateFailure(activity, target, DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, OUTPUT_TOO_LARGE, deviceMayHaveChanged)
			: (text, ToActivity(payload.Encoding));
	}

	private static RestConfGetCapabilitiesActivityResultV1 Capabilities(DeviceActivityRunner runner, string activity, DeviceTarget target, RestConfCapabilities capabilities)
	{
		string[] uris = [.. capabilities.Capabilities.Select(uri => runner.Scrub(uri))];
		RestConfActivityModuleV1[] modules = [.. capabilities.Modules.Select(module => new RestConfActivityModuleV1(runner.Scrub(module.Name), runner.Scrub(module.Revision), runner.Scrub(module.Namespace)))];
		string[] datastores = [.. capabilities.Datastores.Select(datastore => runner.Scrub(datastore))];
		string? version = runner.Scrub(capabilities.YangLibraryVersion);

		// The whole answer is one document to the reader: when it does not fit it is refused, and not cut to a list that looks complete.
		IEnumerable<string?> texts = [.. uris, .. modules.SelectMany(static module => new[] { module.Name, module.Revision, module.Namespace }), .. datastores, version];
		if (runner.BoundOutput(string.Join('\n', texts.Where(static text => text is not null))).Truncated)
		{
			throw runner.CreateFailure(activity, target, DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, OUTPUT_TOO_LARGE, deviceMayHaveChanged: false);
		}

		return new RestConfGetCapabilitiesActivityResultV1 { Capabilities = uris, Modules = modules, Datastores = datastores, YangLibraryVersion = version, Truncated = capabilities.Truncated };
	}

	private static RestConfEncoding? ToClient(RestConfActivityEncoding? encoding) => encoding is { } value ? ToClient(value) : null;

	// The value was checked by Require: it is one of the two that the contract defines.
	private static RestConfEncoding ToClient(RestConfActivityEncoding encoding) => encoding == RestConfActivityEncoding.Xml ? RestConfEncoding.Xml : RestConfEncoding.Json;

	private static RestConfActivityEncoding ToActivity(RestConfEncoding encoding) => encoding switch
	{
		RestConfEncoding.Json => RestConfActivityEncoding.Json,
		RestConfEncoding.Xml => RestConfActivityEncoding.Xml,
		_ => throw new InvalidOperationException("The device answered in an encoding that the contract does not know."),
	};
}
