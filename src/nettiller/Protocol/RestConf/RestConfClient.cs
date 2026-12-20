// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>The client of a credential domain.</summary>
/// <remarks>No member is implemented yet.</remarks>
internal sealed class RestConfClient : IRestConfClient
{
	/// <inheritdoc/>
	public Task<RestConfResponse> GetAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfResponse> PutAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfResponse> PatchEditsAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfResponse> PostAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfResponse> InvokeOperationAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfResponse> DeleteAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceEndpointLease> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Creates the endpoint request of a call to a device: the descriptor of the protocol and the step that connects.</summary>
	/// <param name="target">The device.</param>
	/// <returns>The request that the operation runner takes.</returns>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "A stub: the request will use the options of the client's credential domain.")]
	[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "A stub.")]
	internal DeviceEndpointRequest CreateEndpointRequest(DeviceTarget target) => throw new NotImplementedException();
}
