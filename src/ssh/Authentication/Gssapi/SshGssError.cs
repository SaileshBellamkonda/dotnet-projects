// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The status of a failed GSS-API step.
/// </summary>
/// <remarks>Specification: RFC 4462 sections 2.1 and 3.8.</remarks>
public sealed class SshGssError
{
	/// <summary>Gets the major status code.</summary>
	/// <value>Zero when the mechanism gives none.</value>
	public uint MajorStatus { get; init; }

	/// <summary>Gets the minor status code of the mechanism.</summary>
	/// <value>Zero when the mechanism gives none.</value>
	public uint MinorStatus { get; init; }

	/// <summary>Gets the status text.</summary>
	/// <value>Text for a person. The libraries escape control characters before they show a text of a peer.</value>
	public required string Message { get; init; }
}
