// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The NETCONF client of one credential domain.</summary>
internal sealed partial class NetConfClient(IServiceProvider services, string? domain) : INetConfClient
{
	/// <inheritdoc/>
	public Task<NetConfResult> ApplyChangeAsync(DeviceTarget target, NetConfEditRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> ApplyConfirmedAsync(DeviceTarget target, NetConfEditRequest request, TimeSpan? confirmTimeout = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> ConfirmCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> CancelCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> DiscardChangesAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> CopyConfigAsync(DeviceTarget target, NetConfDatastore source, NetConfDatastore destination, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> DeleteConfigAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> ValidateAsync(DeviceTarget target, NetConfDatastore source, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> KillSessionAsync(DeviceTarget target, uint sessionId, bool dryRun = false, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
