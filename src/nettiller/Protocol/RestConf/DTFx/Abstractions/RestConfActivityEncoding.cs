// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Names the encoding of the data of a RESTCONF activity: the format of a request body and of a body that an activity returns.
/// </summary>
/// <remarks>
/// <para>
/// The contract has an enumeration of its own, with the same two values as the one of the RESTCONF package, so that the contracts reference neither the package nor <c>NetTiller.Core</c>. The activity translates it to the enumeration of
/// the package. The names are written to the orchestration history as text, so a value is never renumbered or renamed.
/// </para>
/// </remarks>
/// <seealso cref="RestConfPutActivityRequestV1"/>
public enum RestConfActivityEncoding
{
	/// <summary>JSON, the media type <c>application/yang-data+json</c> (RFC 8040 section 5.2).</summary>
	Json = 0,

	/// <summary>XML, the media type <c>application/yang-data+xml</c> (RFC 8040 section 5.2).</summary>
	Xml = 1,
}
