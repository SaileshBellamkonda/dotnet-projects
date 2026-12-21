// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Protocol.RestConf;

internal sealed partial class RestConfClient
{
	/// <inheritdoc/>
	public async Task<RestConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		RestConfOptions options = Options;
		DeviceOperationOutcome<RestConfCapabilities> outcome = await Runner.RunAsync(
			CreateEndpointRequest(target),
			RestConfOperations.Capabilities(),
			(scope, token) =>
			{
				RestConfConnection connection = scope.Connection<RestConfConnection>();
				return new ValueTask<RestConfCapabilities>(RestConfCapabilityReader.ReadAsync(connection, options, Logger, token, recorder: RecorderOf(scope, connection, Lists, [])));
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new();
	}

	// What writes the messages of an operation to the transcript of its lease; it writes nothing, and makes no text, when the lease has none.
	private RestConfTranscriptRecorder RecorderOf(DeviceOperationScope scope, RestConfConnection connection, RestConfSecretLists lists, IReadOnlyList<string> pathSecrets) =>
		new(scope.Transcript, scope.Context.OperationName!, Redactor, lists, pathSecrets, connection.Secrets);

	// The key values of the secret lists in what a request names, which a device can repeat in a text.
	private static IReadOnlyList<string> PathSecrets(RestConfSecretLists lists, RestConfRequest request) =>
	[
		.. lists.KeyValues(request.Path),
		.. request.Query?.Point is { } point ? lists.KeyValues(point) : [],
		.. (request.Edits ?? []).Where(static edit => edit is not null).SelectMany(edit => lists.KeyValues(edit.Target).Concat(edit.Point is { } entry ? lists.KeyValues(entry) : [])),
	];

	private ILogger Logger => services.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.NetTiller.Protocol.RestConf") ?? NullLogger.Instance;

	// A datastore is named only to a device that lists it, so that nothing else is sent to one without the datastores of RFC 8527.
	private static async Task RequireDatastoreAsync(RestConfConnection connection, string? datastore, RestConfOptions options, RestConfTranscriptRecorder recorder, CancellationToken cancellationToken)
	{
		if (datastore is null)
		{
			return;
		}

		RestConfCapabilities library = connection.Library ??= await RestConfCapabilityReader.ReadLibraryAsync(connection, options, cancellationToken, recorder: recorder).ConfigureAwait(false);
		if (!library.SupportsNmda || !library.Datastores.Contains(datastore, StringComparer.Ordinal))
		{
			throw new DeviceUnsupportedException("The device does not report the datastore that the request names (RFC 8527).");
		}
	}

	// The connect step of a lease that the caller holds: what the device reports goes into the information of the lease.
	private async ValueTask<DeviceEndpointConnection> ConnectAndDescribeAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken)
	{
		DeviceEndpointConnection connected = await ConnectAsync(context, cancellationToken).ConfigureAwait(false);
		RestConfConnection connection = (RestConfConnection)connected.Connection;
		bool described = false;
		try
		{
			// A lease opens although the access control of the device keeps a part of the description back.
			RestConfCapabilityReader.Failures failures = new();
			RestConfCapabilities capabilities = await RestConfCapabilityReader.ReadAsync(connection, Options, Logger, cancellationToken, failures).ConfigureAwait(false);
			Dictionary<string, string> attributes = new(StringComparer.Ordinal) { ["restconf-root"] = connection.RootPath };
			if (capabilities.YangLibraryVersion is { } version)
			{
				attributes["yang-library-version"] = version;
			}

			DeviceEndpointInfo info = new()
			{
				// RFC 7950 section 5.6.4: the form in which a module is advertised.
				Capabilities =
				[
					.. capabilities.Capabilities,
					.. capabilities.Modules.Select(static module => $"{module.Namespace}?module={module.Name}{(module.Revision is null ? null : $"&revision={module.Revision}")}"),
				],
				Attributes = attributes,
			};
			// What was read only in part is not kept, so that a request with a datastore asks again.
			connection.Library = failures.Any ? null : capabilities;
			described = true;
			return new DeviceEndpointConnection(connection, info);
		}
		finally
		{
			if (!described)
			{
				await connection.DisposeAsync().ConfigureAwait(false);
			}
		}
	}
}
