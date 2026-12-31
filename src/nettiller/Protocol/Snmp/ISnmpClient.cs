// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Detection;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>Reads and writes the variables of SNMP agents.</summary>
/// <remarks>
/// <para>
/// The port is <see cref="DeviceTarget.Port"/>. A target that names none takes the port of the <c>snmp</c> endpoint hint of its device type's platform, and without one port 161.
/// </para>
/// <para>
/// The version is the <c>version</c> setting of that hint (<c>1</c>, <c>2c</c> or <c>3</c>), and without one <see cref="SnmpOptions.DefaultVersion"/> of the credential domain, which is version 3.
/// The community of version 1 and 2c is the password of the target's credentials.
/// </para>
/// </remarks>
public interface ISnmpClient
{
	/// <summary>Reads the variables named by the identifiers.</summary>
	/// <param name="target">The agent.</param>
	/// <param name="oids">The object identifiers to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the variable bindings of the reply.</returns>
	Task<IReadOnlyList<SnmpVarBind>> GetAsync(DeviceTarget target, IReadOnlyList<SnmpOid> oids, CancellationToken cancellationToken = default);

	/// <summary>Reads the variable that follows each identifier.</summary>
	/// <param name="target">The agent.</param>
	/// <param name="oids">The object identifiers to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the variable bindings of the reply.</returns>
	Task<IReadOnlyList<SnmpVarBind>> GetNextAsync(DeviceTarget target, IReadOnlyList<SnmpOid> oids, CancellationToken cancellationToken = default);

	/// <summary>Reads several variables that follow each identifier. A version 1 agent has no such request, so it is sent as GetNext (RFC 3584 section 4.2.1).</summary>
	/// <param name="target">The agent.</param>
	/// <param name="oids">The object identifiers to read.</param>
	/// <param name="nonRepeaters">How many of the identifiers are read once only.</param>
	/// <param name="maxRepetitions">How many variables are read for each of the others.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the variable bindings of the reply.</returns>
	Task<IReadOnlyList<SnmpVarBind>> GetBulkAsync(DeviceTarget target, IReadOnlyList<SnmpOid> oids, int nonRepeaters = 0, int maxRepetitions = 10, CancellationToken cancellationToken = default);

	/// <summary>Writes variables.</summary>
	/// <param name="target">The agent.</param>
	/// <param name="varBinds">The identifiers and the values to write.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the variable bindings of the reply.</returns>
	Task<IReadOnlyList<SnmpVarBind>> SetAsync(DeviceTarget target, IReadOnlyList<SnmpVarBind> varBinds, CancellationToken cancellationToken = default);

	/// <summary>Reads every variable below an identifier, up to <see cref="SnmpOptions.MaxWalkResults"/> and <see cref="SnmpOptions.MaxWalkDuration"/>.</summary>
	/// <param name="target">The agent.</param>
	/// <param name="root">The identifier of the subtree.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while enumerating.</param>
	/// <returns>The variables of the subtree, as they arrive.</returns>
	IAsyncEnumerable<SnmpVarBind> WalkAsync(DeviceTarget target, SnmpOid root, CancellationToken cancellationToken = default);

	/// <summary>Checks that the agent answers.</summary>
	/// <param name="target">The agent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the check.</returns>
	Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default);

	/// <summary>Finds the device type from what the agent says of itself.</summary>
	/// <param name="target">The agent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the detected device types.</returns>
	Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default);
}
