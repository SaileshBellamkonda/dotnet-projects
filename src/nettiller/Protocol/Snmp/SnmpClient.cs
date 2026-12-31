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
	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> GetAsync(SnmpTarget target, IReadOnlyList<SnmpOid> oids, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> GetNextAsync(SnmpTarget target, IReadOnlyList<SnmpOid> oids, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> GetBulkAsync(SnmpTarget target, IReadOnlyList<SnmpOid> oids, int nonRepeaters = 0, int maxRepetitions = 10, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<SnmpVarBind>> SetAsync(SnmpTarget target, IReadOnlyList<SnmpVarBind> varBinds, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public IAsyncEnumerable<SnmpVarBind> WalkAsync(SnmpTarget target, SnmpOid root, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceProbeResult> ProbeAsync(SnmpTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(SnmpTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
