// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Resume.Server;

/// <summary>One connection a session is or was on. The lock of the session guards it.</summary>
/// <remarks>Specification: RFC 4254 section 5.1.</remarks>
internal sealed class SshResumeAttachment(ISshServerSessionOpenRequest request)
{
	public ISshServerSessionOpenRequest Request => request;

	/// <summary>Gets or sets the channel, once it is accepted.</summary>
	public ISshChannel? Channel { get; set; }
}
