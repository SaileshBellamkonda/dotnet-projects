// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The <see cref="INetConfClient"/> of the activity tests: it records each call and answers with a scripted result or failure. The real client is proven by the tests of the package.
/// </summary>
internal sealed class NetConfFakeClient : INetConfClient
{
	internal List<string> Calls { get; } = [];

	internal List<DeviceTarget> Targets { get; } = [];

	internal List<NetConfEditRequest> Edits { get; } = [];

	internal List<NetConfFilter?> Filters { get; } = [];

	internal List<TimeSpan?> ConfirmTimeouts { get; } = [];

	internal List<string> PersistIds { get; } = [];

	internal Func<string, CancellationToken, Task<NetConfResult>>? Answer { get; set; }

	internal NetConfCapabilities Capabilities { get; set; } = new();

	private Task<NetConfResult> Call(string name, DeviceTarget target, CancellationToken cancellationToken)
	{
		Calls.Add(name);
		Targets.Add(target);
		return Answer is null ? Task.FromResult(new NetConfResult()) : Answer(name, cancellationToken);
	}

	public Task<NetConfResult> GetAsync(DeviceTarget target, NetConfFilter? filter = null, CancellationToken cancellationToken = default)
	{
		Filters.Add(filter);
		return Call("get", target, cancellationToken);
	}

	public Task<NetConfResult> GetConfigAsync(DeviceTarget target, NetConfDatastore source, NetConfFilter? filter = null, CancellationToken cancellationToken = default)
	{
		Filters.Add(filter);
		return Call($"get-config {source}", target, cancellationToken);
	}

	public async Task<NetConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		_ = await Call("capabilities", target, cancellationToken);
		return Capabilities;
	}

	public Task<NetConfResult> ApplyChangeAsync(DeviceTarget target, NetConfEditRequest request, CancellationToken cancellationToken = default)
	{
		Edits.Add(request);
		return Call("apply-change", target, cancellationToken);
	}

	public Task<NetConfResult> ApplyConfirmedAsync(DeviceTarget target, NetConfEditRequest request, TimeSpan? confirmTimeout = null, CancellationToken cancellationToken = default)
	{
		Edits.Add(request);
		ConfirmTimeouts.Add(confirmTimeout);
		return Call("apply-confirmed", target, cancellationToken);
	}

	public Task<NetConfResult> ConfirmCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default)
	{
		PersistIds.Add(persistId);
		return Call("confirm-commit", target, cancellationToken);
	}

	public Task<NetConfResult> DiscardChangesAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default) => Call("discard-changes", target, cancellationToken);

	public Task<NetConfResult> CancelCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default)
	{
		PersistIds.Add(persistId);
		return Call("cancel-commit", target, cancellationToken);
	}

	public Task<NetConfResult> CopyConfigAsync(DeviceTarget target, NetConfDatastore source, NetConfDatastore destination, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<NetConfResult> DeleteConfigAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<NetConfResult> ValidateAsync(DeviceTarget target, NetConfDatastore source, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<NetConfResult> KillSessionAsync(DeviceTarget target, uint sessionId, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<INetConfSession> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
