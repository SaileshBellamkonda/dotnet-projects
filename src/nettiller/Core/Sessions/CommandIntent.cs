// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// What the caller of a command declares about it. It decides one thing only: whether a failure after the command was sent can be retried.
/// </summary>
/// <remarks>
/// <para>
/// It is a declaration, never inferred: the session does not read the command text to decide it. Nothing else reads it: the write gate, a command policy, approvals, redaction and the session record treat a command the same whatever it declares.
/// </para>
/// </remarks>
/// <seealso cref="CommandOptions.Intent"/>
public enum CommandIntent
{
	/// <summary>The command may change the device. This is the default: once it was written, no failure of the call is retriable.</summary>
	MayChange = 0,

	/// <summary>The command only reads, so repeating it is safe: a failure after it was written keeps the retriability of its type.</summary>
	ReadOnly = 1,
}
