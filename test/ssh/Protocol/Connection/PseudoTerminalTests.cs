// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>Reading a pseudo-terminal request and its modes (RFC 4254 sections 6.2 and 8, RFC 8160 section 3).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class PseudoTerminalTests
{
	private const byte END = 0;
	private const byte VINTR = 1;
	private const byte UNKNOWN = 99;
	private const byte IUTF8 = 42;
	private const byte ECHO = 53;
	private const byte STOP = 160;

	private static readonly SshTerminalMode s_interrupt = new(VINTR, 3);
	private static readonly SshTerminalMode s_echo = new(ECHO, 1);

	[Fact]
	[Trait("Case", "TC-SESSREQ-006")]
	public void Request_GivesTypeSizeAndModes()
	{
		SshTerminalRequest terminal = SshSessionRequests.ParsePseudoTerminal(Request(Modes(s_interrupt, s_echo)));

		Assert.Equal("xterm", terminal.Type);
		Assert.Equal(new SshTerminalSize(80, 24, 640, 480), terminal.Size);
		Assert.Equal([s_interrupt, s_echo], terminal.Modes);
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-007")]
	public void Opcode160_StopsTheParsing()
	{
		byte[] modes = new PeerDataWriter().WriteByte(VINTR).WriteUInt32(3).WriteByte(STOP).WriteByte(ECHO).WriteUInt32(1).WriteByte(END).ToArray();

		SshTerminalRequest terminal = SshSessionRequests.ParsePseudoTerminal(Request(modes));

		Assert.Equal([s_interrupt], terminal.Modes);
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-008")]
	public void UnknownOpcode_IsReadWithItsValue()
	{
		SshTerminalRequest terminal = SshSessionRequests.ParsePseudoTerminal(Request(Modes(s_interrupt, new SshTerminalMode(UNKNOWN, 5), s_echo)));

		Assert.Contains(s_interrupt, terminal.Modes);
		Assert.Contains(s_echo, terminal.Modes);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SESSREQ-009")]
	public void TruncatedModes_GiveTheCompletePairs(bool insideAnArgument)
	{
		PeerDataWriter modes = new PeerDataWriter().WriteByte(VINTR).WriteUInt32(3);

		if (insideAnArgument)
		{
			modes.WriteByte(ECHO).WriteByte(0);
		}

		SshTerminalRequest terminal = SshSessionRequests.ParsePseudoTerminal(Request(modes.ToArray()));

		Assert.Equal([s_interrupt], terminal.Modes);
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-010")]
	public void Iutf8_IsGiven()
	{
		SshTerminalRequest terminal = SshSessionRequests.ParsePseudoTerminal(Request(Modes(new SshTerminalMode(IUTF8, 1))));

		Assert.Equal([new SshTerminalMode(IUTF8, 1)], terminal.Modes);
	}

	private static byte[] Modes(params SshTerminalMode[] modes)
	{
		PeerDataWriter writer = new();

		foreach (SshTerminalMode mode in modes)
		{
			writer.WriteByte(mode.Opcode).WriteUInt32(mode.Value);
		}

		return writer.WriteByte(END).ToArray();
	}

	private static SshRequest Request(byte[] modes) => new(
		SshSessionRequestNames.PSEUDO_TERMINAL,
		new PeerDataWriter().WriteString("xterm").WriteUInt32(80).WriteUInt32(24).WriteUInt32(640).WriteUInt32(480).WriteString(modes).ToArray(),
		WantReply: true);
}
