// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How long uncommitted lines in a candidate configuration live, and who can see them.
/// </summary>
/// <remarks>
/// The value decides what a session must do before it leaves configuration mode or ends, and whether a commit issued from a new session means anything.
/// </remarks>
public enum CandidateLifetime
{
	/// <summary>The platform has no candidate configuration (<see cref="CommitModel.None"/> and <see cref="CommitModel.Immediate"/>).</summary>
	None = 0,

	/// <summary>The candidate belongs to the session and is dropped when the session leaves configuration mode or ends (IOS-XR, VyOS). A commit from a new session commits nothing.</summary>
	Session = 1,

	/// <summary>The candidate outlives the session (Nokia SR Linux <c>candidate private</c>). Lines left in it are still there when it is entered again, so the engine discards them on entry and on exit.</summary>
	Persistent = 2,

	/// <summary>The candidate is shared by every administrator and outlives the session (Junos, PAN-OS). A later commit by anyone activates what is pending.</summary>
	Shared = 3,
}
