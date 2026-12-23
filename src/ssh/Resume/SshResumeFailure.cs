// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>
/// Why a session could not be resumed.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshResumeFailure
{
	/// <summary>No reason is known.</summary>
	None = 0,

	/// <summary>The server or the connection does not support resume.</summary>
	NotAvailable = 1,

	/// <summary>The server holds no session the client may attach to.</summary>
	Refused = 2,

	/// <summary>The server shows another host key than the first connection did.</summary>
	HostKeyChanged = 3,

	/// <summary>Data that was not received can no longer be sent again; the session ended.</summary>
	ReplayLost = 4,

	/// <summary>The server cannot decide now; the session is still held and a later attempt may succeed.</summary>
	TryLater = 5,
}
