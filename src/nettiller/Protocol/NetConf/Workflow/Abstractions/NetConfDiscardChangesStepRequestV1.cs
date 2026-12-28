// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// Represents a request to reset the candidate datastore to the running configuration.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 8.3.4.2. It also discards the changes that others left in the candidate. It is safe to deliver again.
/// </para>
/// </remarks>
/// <seealso cref="NetConfDiscardChangesStepResultV1"/>
public sealed record NetConfDiscardChangesStepRequestV1(DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the datastore that is reset.
	/// </summary>
	/// <value><see cref="NetConfStepDatastore.Candidate"/>, the only value that <c>discard-changes</c> knows; another one is refused.</value>
	public NetConfStepDatastore Target { get; init; } = NetConfStepDatastore.Candidate;
}
