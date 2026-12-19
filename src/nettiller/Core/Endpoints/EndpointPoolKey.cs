// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// What a pooled endpoint connection may be served to: only a request with the same identity of the device, protocol, device type, credentials and pool group.
/// </summary>
/// <param name="Identity">The identity of the device, in upper case.</param>
/// <param name="Protocol">The key of the endpoint protocol.</param>
/// <param name="DeviceType">The device type.</param>
/// <param name="CredentialFingerprint">The keyed hash of the decoded credentials.</param>
/// <param name="Group">The pool group of the lease.</param>
internal readonly record struct EndpointPoolKey(string Identity, string Protocol, string DeviceType, string CredentialFingerprint, string Group)
{
	/// <inheritdoc/>
	public override string ToString() => "EndpointPoolKey { redacted }";
}
