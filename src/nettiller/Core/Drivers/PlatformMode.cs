// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The mode a device CLI session is in, as the prompt shows it.
/// </summary>
/// <remarks>
/// <para>
/// The session derives the mode from the last prompt it read, with the rules in <see cref="PromptSpec.Modes"/> of the platform: the first rule whose pattern matches the prompt wins, and a
/// prompt that no rule matches is <see cref="User"/>. The mode is therefore always a property of what the device printed last, never a guess from what was sent.
/// </para>
/// <para>
/// This is the mode of the session. It is not <see cref="DeviceModeKind"/>, which names the mode a <see cref="DeviceModeException"/> failed to enter or leave.
/// </para>
/// </remarks>
public enum PlatformMode
{
	/// <summary>The mode is not known: before the first prompt was read, or after a read failed and the shell state is suspect.</summary>
	Unknown = 0,

	/// <summary>The unprivileged mode a login lands in (a <c>&gt;</c> prompt on most network platforms, a <c>$</c> shell on Linux).</summary>
	User = 1,

	/// <summary>The privileged mode (a <c>#</c> prompt; a root shell on Linux).</summary>
	Enable = 2,

	/// <summary>A configuration mode in which lines are entered (<c>(config)#</c>, an <c>[edit]</c> context) and which takes effect as defined by the platform's <see cref="CommitSpec"/>.</summary>
	Config = 3,

	/// <summary>A configuration mode that works on an explicit candidate datastore, for example <c>candidate private</c> on Nokia SR Linux.</summary>
	Candidate = 4,
}
