// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Ssh;
using GoldBull.NetTiller.Protocol.Telnet;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The one vocabulary that tests use to name the two first-party session protocols, so that no test spells a protocol key in a way of its own.
/// </summary>
/// <remarks>
/// <para>
/// The keys are the constants that the protocol packages own (<see cref="SshOptions.PROTOCOL_KEY"/> and <see cref="TelnetOptions.PROTOCOL_KEY"/>), so a change of a key reaches every test through one place. A test that needs the
/// descriptor of a protocol builds it with <c>TransportDescriptor.ForSshLike()</c> or <c>TransportDescriptor.ForTelnetLike()</c> (<see cref="TransportDescriptorFactories"/>), which take the key from here.
/// </para>
/// </remarks>
public static class TestProtocols
{
	/// <summary>The key of the SSH protocol, which is the constant the SSH package owns.</summary>
	public const string SSH = SshOptions.PROTOCOL_KEY;

	/// <summary>The key of the Telnet protocol, which is the constant the Telnet package owns.</summary>
	public const string TELNET = TelnetOptions.PROTOCOL_KEY;
}
