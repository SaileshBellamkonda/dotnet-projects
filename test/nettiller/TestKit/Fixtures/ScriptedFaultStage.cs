// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The point of a SSH connection at which a <see cref="ScriptedFault"/> strikes.
/// </summary>
internal enum ScriptedFaultStage
{
	/// <summary>The server sends an <c>SSH_MSG_DISCONNECT</c> as soon as the key exchange is done, before the client can authenticate.</summary>
	KeyExchange,

	/// <summary>The server sends an <c>SSH_MSG_DISCONNECT</c> as soon as the user is logged in, before a channel is opened.</summary>
	Login,

	/// <summary>The server sends an <c>SSH_MSG_DISCONNECT</c> when a line typed into the open shell arrives (instead of answering it).</summary>
	ShellLine,

	/// <summary>The server accepts an <c>exec</c> request (SCP) and answers it with an SCP error line: the byte 2, the text, a line feed.</summary>
	ScpErrorLine,

	/// <summary>The server sends an <c>SSH_MSG_DISCONNECT</c> when an <c>exec</c> request (SCP) arrives.</summary>
	ScpDisconnect,
}
