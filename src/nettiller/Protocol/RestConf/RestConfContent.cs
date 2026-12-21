// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Which nodes a read returns: the <c>content</c> query parameter.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 4.8.1.</para>
/// </remarks>
public enum RestConfContent
{
	/// <summary>Configuration data only: <c>config</c>.</summary>
	Config = 0,

	/// <summary>State data only: <c>nonconfig</c>.</summary>
	NonConfig = 1,

	/// <summary>Both, which the protocol does by default: <c>all</c>.</summary>
	All = 2,
}
