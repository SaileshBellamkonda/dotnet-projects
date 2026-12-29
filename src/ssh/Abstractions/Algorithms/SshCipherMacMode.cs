// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// Whether a cipher needs a negotiated MAC.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 6.4; RFC 5647 section 5.1; draft-ietf-sshm-chacha20-poly1305-04 section 5.
/// </para>
/// </remarks>
public enum SshCipherMacMode
{
	/// <summary>The cipher does not authenticate, and a MAC is negotiated.</summary>
	Separate,

	/// <summary>The cipher authenticates by itself, and the MAC lists are ignored for its direction.</summary>
	Integrated,

	/// <summary>
	/// The cipher authenticates by itself, and its name is also offered in the MAC lists: it is used as both or as
	/// neither.
	/// </summary>
	IntegratedSameName,
}
