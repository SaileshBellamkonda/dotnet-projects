// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// Represents a request to read a configuration datastore of a device.
/// </summary>
/// <param name="Source">The datastore to read.</param>
/// <param name="FilterXml">The content of a subtree filter, as for <see cref="NetConfGetStepRequestV1.FilterXml"/>, or <see langword="null"/> for the whole datastore.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 7.1. A device without the capability of the datastore refuses the step with <c>[NT:Unsupported]</c>. The request is kept verbatim in the workflow history, so never put a secret in it.
/// </para>
/// </remarks>
/// <seealso cref="NetConfGetConfigStepResultV1"/>
public sealed record NetConfGetConfigStepRequestV1(NetConfStepDatastore Source = NetConfStepDatastore.Running, string? FilterXml = null, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfGetConfigStepRequestV1 {{ Source = {Source}, FilterLength = {FilterXml?.Length ?? 0} }}");
}
