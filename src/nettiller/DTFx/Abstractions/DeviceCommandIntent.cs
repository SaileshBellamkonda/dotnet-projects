// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// What the caller of a command activity declares about its commands. It decides one thing only: whether a failure after a command was sent can be retried.
/// </summary>
/// <remarks>
/// <para>
/// It is a declaration, never inferred from the command text. Nothing else reads it: the write gate, a command policy, approvals, redaction and the session record treat the commands the same whatever it says.
/// </para>
/// <para>
/// It is persisted with the activity input. An input without it loads as <see cref="MayChange"/>.
/// </para>
/// </remarks>
public enum DeviceCommandIntent
{
	/// <summary>The commands may change the device. This is the default: once a command was sent, a read that timed out, a lost connection or prompt, a failed read and a failed parse are not retriable. Neither are the activity's own time limit and a failure that nothing classifies, also when they come before the first command.</summary>
	MayChange = 0,

	/// <summary>The commands only read, so repeating them is safe: a failure keeps the retriability of its kind.</summary>
	ReadOnly = 1,
}
