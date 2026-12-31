// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Detection;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The SNMP client.</summary>
internal sealed class SnmpClient : ISnmpClient
{
	/// <summary>Gets the options of the client.</summary>
	/// <value>The defaults, unless set.</value>
	internal SnmpOptions Options { get; init; } = new();

	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> GetAsync(DeviceTarget target, IReadOnlyList<SnmpOid> oids, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> GetNextAsync(DeviceTarget target, IReadOnlyList<SnmpOid> oids, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> GetBulkAsync(DeviceTarget target, IReadOnlyList<SnmpOid> oids, int nonRepeaters = 0, int maxRepetitions = 10, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> SetAsync(DeviceTarget target, IReadOnlyList<SnmpVarBind> varBinds, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public IAsyncEnumerable<SnmpVarBind> WalkAsync(DeviceTarget target, SnmpOid root, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
