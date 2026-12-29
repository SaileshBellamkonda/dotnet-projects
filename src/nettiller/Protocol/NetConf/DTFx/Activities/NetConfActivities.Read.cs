// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

internal sealed partial class NetConfActivities
{
	/// <inheritdoc/>
	public async Task<NetConfGetCapabilitiesActivityResultV1> GetCapabilitiesAsync(NetConfGetCapabilitiesActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = NetConfActivityConstants.ACTIVITY_NETCONF_GET_CAPABILITIES_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);

		return await runner.RunAsync(
			activity,
			target,
			async token => Capabilities(runner, activity, target, await Guard(runner, activity, target, () => _client.GetCapabilitiesAsync(target, token)).ConfigureAwait(false)),
			_reads).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfGetActivityResultV1> GetAsync(NetConfGetActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = NetConfActivityConstants.ACTIVITY_NETCONF_GET_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		NetConfFilter? filter = Filter(runner, activity, target, request.FilterXml);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				NetConfResult result = await Guard(runner, activity, target, () => _client.GetAsync(target, filter, token)).ConfigureAwait(false);
				return new NetConfGetActivityResultV1(Bounded(runner, activity, target, result.Xml), result.Truncated);
			},
			_reads).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfGetConfigActivityResultV1> GetConfigAsync(NetConfGetConfigActivityRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceActivityRunner runner = _context.Runner;
		string activity = NetConfActivityConstants.ACTIVITY_NETCONF_GET_CONFIG_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Refuse(runner, activity, target, Enum.IsDefined(request.Source) ? null : "The datastore is not one that the activity knows.");
		NetConfFilter? filter = Filter(runner, activity, target, request.FilterXml);

		return await runner.RunAsync(
			activity,
			target,
			async token =>
			{
				NetConfResult result = await Guard(runner, activity, target, () => _client.GetConfigAsync(target, ToClient(request.Source), filter, token)).ConfigureAwait(false);
				return new NetConfGetConfigActivityResultV1(Bounded(runner, activity, target, result.Xml), result.Truncated);
			},
			_reads).ConfigureAwait(false);
	}

	private static NetConfFilter? Filter(DeviceActivityRunner runner, string activity, DeviceTarget target, string? xml)
	{
		if (xml is null)
		{
			return null;
		}

		Refuse(runner, activity, target, NetConfData.Parse(xml, NetConfActivityConstants.MAX_FILTER_LENGTH) is null ? FILTER_REFUSED : null);
		return new() { Subtree = xml };
	}

	// Data is whole or the activity fails: a document that was cut is not valid data, so it is not returned.
	private static string? Bounded(DeviceActivityRunner runner, string activity, DeviceTarget target, string? data)
	{
		(string? text, bool truncated) = runner.BoundOutput(data);
		return truncated ? throw runner.CreateFailure(activity, target, DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, OUTPUT_TOO_LARGE, deviceMayHaveChanged: false) : text;
	}

	private static NetConfGetCapabilitiesActivityResultV1 Capabilities(DeviceActivityRunner runner, string activity, DeviceTarget target, NetConfCapabilities capabilities)
	{
		string[] uris = [.. capabilities.Capabilities.Select(uri => runner.Scrub(uri))];
		NetConfActivityModuleV1[] modules = [.. capabilities.Models.Select(module => new NetConfActivityModuleV1(runner.Scrub(module.Name), runner.Scrub(module.Namespace), runner.Scrub(module.Revision)))];

		// The whole answer is one document to the reader: when it does not fit it is refused, and not cut to a list that looks complete.
		_ = Bounded(runner, activity, target, string.Join('\n', uris.Concat(modules.SelectMany(static module => new[] { module.Name, module.Namespace ?? string.Empty, module.Revision ?? string.Empty }))));

		return new()
		{
			Capabilities = uris,
			Modules = modules,
			SupportsCandidate = capabilities.SupportsCandidate,
			SupportsWritableRunning = capabilities.SupportsWritableRunning,
			SupportsConfirmedCommit = capabilities.SupportsConfirmedCommit,
			SupportsValidate = capabilities.SupportsValidate,
			SupportsRollbackOnError = capabilities.SupportsRollbackOnError,
			SupportsStartup = capabilities.SupportsStartup,
			SupportsXPath = capabilities.SupportsXPath,
			Truncated = capabilities.Truncated,
		};
	}

	private static NetConfDatastore ToClient(NetConfActivityDatastore datastore) => datastore switch
	{
		NetConfActivityDatastore.Running => NetConfDatastore.Running,
		NetConfActivityDatastore.Candidate => NetConfDatastore.Candidate,
		_ => NetConfDatastore.Startup,
	};
}
