// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Whose text a write to the device carries: text that the caller of the session handed over, or text that the engine writes by itself.
/// </summary>
/// <remarks>
/// <para>
/// The origin is decided where the text enters the session, by the member the caller invoked, and it travels with the write down to <see cref="SessionContext"/>, the one place that writes to the transport. A member that
/// writes names the origin of each write it makes; there is no default, so a new write path cannot be added without deciding it.
/// </para>
/// <para>
/// A driver hook writes through the driver surface of the context (<see cref="DriverContext.WriteLineAsync"/>, <see cref="DriverContext.WriteAsync"/>), and that surface is always <see cref="WriteOrigin.Engine"/>. A text that a
/// caller chose and that a hook places on a line (the configuration-mode command, the comment of a commit) is therefore written as engine text; whatever judges the text of a caller has to judge it where the caller hands it
/// to the session.
/// </para>
/// <para>
/// Not every write to a device passes the session context. A capability provider is handed the transport itself (<see cref="DeviceCapabilityContext.DeviceTransport"/>) and opens channels on the connection behind it, such as an
/// SSH exec channel or a file channel, and a file transfer works on the transport of its own connection; what such a channel carries is not written by <see cref="SessionContext"/>, so it has no origin. The origin
/// classifies the writes of the session only.
/// </para>
/// </remarks>
internal enum WriteOrigin
{
	/// <summary>The text came from the caller: a command, a configuration line, or raw text that the caller passed to the session. This is the value of an origin nobody set, so an undecided write counts as the caller's.</summary>
	Caller = 0,

	/// <summary>The engine wrote the text by itself: the Enter that opens the session or finds the prompt, the lines of a driver hook, the answer to a pager or a question, the probes of detection, the commands of a file transfer, and the default command of a configuration retrieval.</summary>
	Engine = 1,
}
