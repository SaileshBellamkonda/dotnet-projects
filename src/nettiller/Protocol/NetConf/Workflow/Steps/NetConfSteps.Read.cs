// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

internal sealed partial class NetConfSteps
{
	/// <inheritdoc/>
	public async Task<NetConfGetCapabilitiesStepResultV1> GetCapabilitiesAsync(NetConfGetCapabilitiesStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_GET_CAPABILITIES_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);

		return await runner.RunAsync(
			step,
			target,
			async token => Capabilities(runner, step, target, await Guard(runner, step, target, () => _client.GetCapabilitiesAsync(target, token)).ConfigureAwait(false)),
			_reads,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfGetStepResultV1> GetAsync(NetConfGetStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_GET_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		NetConfFilter? filter = Filter(runner, step, target, request.FilterXml);

		return await runner.RunAsync(
			step,
			target,
			async token =>
			{
				NetConfResult result = await Guard(runner, step, target, () => _client.GetAsync(target, filter, token)).ConfigureAwait(false);
				return new NetConfGetStepResultV1(Bounded(runner, step, target, result.Xml), result.Truncated);
			},
			_reads,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfGetConfigStepResultV1> GetConfigAsync(NetConfGetConfigStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_GET_CONFIG_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Refuse(runner, step, target, Enum.IsDefined(request.Source) ? null : "The datastore is not one that the step knows.");
		NetConfFilter? filter = Filter(runner, step, target, request.FilterXml);

		return await runner.RunAsync(
			step,
			target,
			async token =>
			{
				NetConfResult result = await Guard(runner, step, target, () => _client.GetConfigAsync(target, ToClient(request.Source), filter, token)).ConfigureAwait(false);
				return new NetConfGetConfigStepResultV1(Bounded(runner, step, target, result.Xml), result.Truncated);
			},
			_reads,
			cancellationToken).ConfigureAwait(false);
	}

	private static NetConfFilter? Filter(DeviceStepRunner runner, string step, DeviceTarget target, string? xml)
	{
		if (xml is null)
		{
			return null;
		}

		Refuse(runner, step, target, NetConfStepData.Parse(xml, NetConfStepConstants.MAX_FILTER_LENGTH) is null ? FILTER_REFUSED : null);
		return new() { Subtree = xml };
	}

	// Data is whole or the step fails: a document that was cut is not valid data, so it is not returned.
	private static string? Bounded(DeviceStepRunner runner, string step, DeviceTarget target, string? data)
	{
		(string? text, bool truncated) = runner.BoundOutput(data);
		return truncated ? throw runner.CreateFailure(step, target, DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, OUTPUT_TOO_LARGE, deviceMayHaveChanged: false) : text;
	}

	private static NetConfGetCapabilitiesStepResultV1 Capabilities(DeviceStepRunner runner, string step, DeviceTarget target, NetConfCapabilities capabilities)
	{
		string[] uris = [.. capabilities.Capabilities.Select(uri => runner.Scrub(uri))];
		NetConfStepModuleV1[] modules = [.. capabilities.Models.Select(module => new NetConfStepModuleV1(runner.Scrub(module.Name), runner.Scrub(module.Namespace), runner.Scrub(module.Revision)))];

		// The whole answer is one document to the reader: when it does not fit it is refused, and not cut to a list that looks complete.
		_ = Bounded(runner, step, target, string.Join('\n', uris.Concat(modules.SelectMany(static module => new[] { module.Name, module.Namespace ?? string.Empty, module.Revision ?? string.Empty }))));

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

	private static NetConfDatastore ToClient(NetConfStepDatastore datastore) => datastore switch
	{
		NetConfStepDatastore.Running => NetConfDatastore.Running,
		NetConfStepDatastore.Candidate => NetConfDatastore.Candidate,
		_ => NetConfDatastore.Startup,
	};
}
