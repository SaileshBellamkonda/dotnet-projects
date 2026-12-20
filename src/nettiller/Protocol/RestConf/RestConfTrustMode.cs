// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// How the certificate of a RESTCONF server is trusted.
/// </summary>
public enum RestConfTrustMode
{
	/// <summary>The validation of the platform decides: a path to a trusted root, the validity period and the host name.</summary>
	System,

	/// <summary>Only the pins of <see cref="RestConfTlsOptions.ServerCertificatePins"/> decide; the trust store of the platform is not asked.</summary>
	PinnedOnly,

	/// <summary>The validation of the platform and a pin are both needed.</summary>
	SystemAndPinned,
}
