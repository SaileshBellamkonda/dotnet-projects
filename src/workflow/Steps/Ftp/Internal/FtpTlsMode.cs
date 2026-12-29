// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Where a session starts TLS: the values of the connection setting <c>Tls</c>.</summary>
internal enum FtpTlsMode
{
	/// <summary>The session starts in plain text and turns to TLS before the sign-in (<c>AUTH TLS</c>).</summary>
	Explicit,

	/// <summary>TLS from the first byte.</summary>
	Implicit,

	/// <summary>No TLS. Refused unless the options allow plain text.</summary>
	None,
}
