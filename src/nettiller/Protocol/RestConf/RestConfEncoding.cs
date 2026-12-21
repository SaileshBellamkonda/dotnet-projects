// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The encoding of the YANG data in a RESTCONF message.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 5.2.</para>
/// </remarks>
public enum RestConfEncoding
{
	/// <summary>JSON, the media type <c>application/yang-data+json</c>.</summary>
	Json = 0,

	/// <summary>XML, the media type <c>application/yang-data+xml</c>.</summary>
	Xml = 1,
}
