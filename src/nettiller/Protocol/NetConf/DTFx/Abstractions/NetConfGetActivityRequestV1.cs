// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents a request to read the running configuration and the state data of a device.
/// </summary>
/// <param name="FilterXml">The content of a subtree filter: one or more elements in their namespaces (RFC 6241 section 6), or <see langword="null"/> to read everything. At most <see cref="NetConfActivityConstants.MAX_FILTER_LENGTH"/> characters.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 7.7. The filter must be well-formed, without a document type declaration; the activity refuses anything else with <c>[NT:Unsupported]</c> before it contacts the device. The request is kept verbatim in the orchestration history, so never put a secret in it.
/// </para>
/// </remarks>
/// <seealso cref="NetConfGetActivityResultV1"/>
public sealed record NetConfGetActivityRequestV1(string? FilterXml = null, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfGetActivityRequestV1 {{ FilterLength = {FilterXml?.Length ?? 0} }}");
}
