// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The states of a session, from the first byte of the connection to the close.
/// </summary>
/// <remarks>
/// <para>
/// A session moves <see cref="Connecting"/>, <see cref="Authenticated"/>, <see cref="Preparing"/>, <see cref="Ready"/>. An operation takes it to <see cref="Busy"/> and back to
/// <see cref="Ready"/>, or to <see cref="Poisoned"/> when the engine can no longer vouch for what the shell is doing. A poisoned session still runs operations the caller asks for,
/// but it skips the graceful logout and is never pooled. When the session itself gave up on an operation it has also aborted its transport (if the transport can be aborted), so a further
/// operation on it fails with a connection error; a session that a caller only marked as poisoned keeps its connection. <see cref="Closing"/> and <see cref="Closed"/> end every session.
/// </para>
/// </remarks>
internal enum SessionState
{
	/// <summary>The transport is being opened. No text has been exchanged.</summary>
	Connecting,

	/// <summary>The transport is open and the user is authenticated. The login hook of the platform runs here.</summary>
	Authenticated,

	/// <summary>The session finds its first prompt and runs the setup steps of the platform.</summary>
	Preparing,

	/// <summary>The session is at a prompt and idle.</summary>
	Ready,

	/// <summary>One operation is running. A second one is refused.</summary>
	Busy,

	/// <summary>An operation ended abnormally (cancelled mid-read, the limit hit, a timeout after a write), so the state of the shell is not known.</summary>
	Poisoned,

	/// <summary>The session is closing: the graceful logout runs if the state is known, then the transport is closed within its bound.</summary>
	Closing,

	/// <summary>The session is closed.</summary>
	Closed,
}
