// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The kind of credential that a RESTCONF request is authenticated with (RFC 8040 section 2.5).
/// </summary>
public enum RestConfAuthenticationMode
{
	/// <summary>The first that the credentials hold of: a client certificate, a bearer token, a user name with a password.</summary>
	Auto,

	/// <summary>A client certificate, presented in the TLS handshake.</summary>
	Certificate,

	/// <summary>A bearer token (RFC 6750).</summary>
	Bearer,

	/// <summary>A user name and a password (RFC 7617).</summary>
	Basic,
}
