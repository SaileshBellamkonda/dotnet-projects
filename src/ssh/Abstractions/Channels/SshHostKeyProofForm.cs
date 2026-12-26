// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Channels;

/// <summary>Which names a proof of host keys is made under.</summary>
/// <remarks>Specification: draft-ietf-sshm-hostkey-update-02 sections 2.2 and 2.2.2.</remarks>
[Experimental("GBSSH007", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/host-key-rotation.html")]
public enum SshHostKeyProofForm
{
	/// <summary>The names of the draft.</summary>
	Standard,

	/// <summary>The older names with a domain, whose proof signs that name.</summary>
	Vendor,
}
