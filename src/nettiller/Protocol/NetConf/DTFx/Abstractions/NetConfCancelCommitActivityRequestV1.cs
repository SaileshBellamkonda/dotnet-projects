// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents a request to cancel a pending confirmed commit, so that the device reverts at once instead of at the confirm timeout.
/// </summary>
/// <param name="PersistId">The token that the confirmed commit returned: 16 to 256 ASCII letters, digits, dots, underscores, tildes or hyphens. It names one pending commit and ends with it, and the orchestration history holds it.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 8.4.4.1. Only the activities have it: it is what an orchestration calls when the read-back after a confirmed change does not show the change.
/// </para>
/// <para>
/// <b>Delivering the activity again.</b> A cancelled commit no longer has the token, so the device refuses a second delivery. The device is in the reverted state either way.
/// </para>
/// </remarks>
/// <seealso cref="NetConfCancelCommitActivityResultV1"/>
public sealed record NetConfCancelCommitActivityRequestV1(string PersistId, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Returns a string that describes the request and holds no persist token and no connection override.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfCancelCommitActivityRequestV1 {{ PersistIdLength = {PersistId?.Length ?? 0} }}");
}
