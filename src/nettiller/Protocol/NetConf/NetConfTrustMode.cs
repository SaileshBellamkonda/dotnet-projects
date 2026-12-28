// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// How the certificate of a NETCONF server is trusted.
/// </summary>
/// <remarks>Specification: RFC 7589 section 5 (the server certificate is validated by the certification path, or matches one that another trusted mechanism gave).</remarks>
public enum NetConfTrustMode
{
	/// <summary>The validation of the platform decides, with the trust store of the system, and the certificate has to name the host.</summary>
	System = 0,

	/// <summary>A pin decides: the certificate of the server is pinned, or a verified path leads from it to a pinned authority.</summary>
	PinnedOnly = 1,

	/// <summary>The validation of the platform has to succeed and a pin has to match.</summary>
	SystemAndPinned = 2,
}
