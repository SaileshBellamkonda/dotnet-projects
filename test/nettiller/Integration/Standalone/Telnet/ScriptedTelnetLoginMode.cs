// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Threading.Channels;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>Whether <see cref="ScriptedTelnetServer"/> simulates an in-band login exchange before handing control to the scripted device.</summary>
internal enum ScriptedTelnetLoginMode
{
	/// <summary>Prompts for a user name then a password (the default: every registered platform but the terminal-server one).</summary>
	UsernamePassword,

	/// <summary>Reads and writes nothing before the scripted device takes over (the terminal-server login).</summary>
	None,
}
