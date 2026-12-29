// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// The data of the session requests, checked against bytes the test writes itself, and read back.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 6 and 8; RFC 4335 section 3.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionRequestCodecTests
{
	[Fact]
	[Trait("Case", "TC-SESSREQ-006")]
	public void PseudoTerminal_WritesTypeSizeAndModes_WithTheEndMarker()
	{
		SshTerminalRequest terminal = new()
		{
			Type = "vt100",
			Size = new SshTerminalSize(100, 30, 800, 600),
			Modes = [new SshTerminalMode(1, 3), new SshTerminalMode(53, 1)],
		};

		SshRequest request = SshSessionRequests.PseudoTerminal(terminal);

		byte[] modes = new PeerDataWriter().WriteByte(1).WriteUInt32(3).WriteByte(53).WriteUInt32(1).WriteByte(0).ToArray();
		byte[] expected = new PeerDataWriter().WriteString("vt100").WriteUInt32(100).WriteUInt32(30).WriteUInt32(800).WriteUInt32(600).WriteString(modes).ToArray();
		Assert.Equal(SshSessionRequestNames.PSEUDO_TERMINAL, request.Name);
		Assert.True(request.WantReply);
		Assert.Equal(expected, request.Data.ToArray());
	}

	[Theory]
	[InlineData(0)]
	[InlineData(160)]
	[Trait("Case", "TC-SESSREQ-007")]
	public void PseudoTerminal_RefusesAnOpcodeThatWouldEndTheModes(byte opcode)
	{
		SshTerminalRequest terminal = new() { Type = "vt100", Modes = [new SshTerminalMode(opcode, 1)] };

		Assert.Throws<ArgumentException>(() => SshSessionRequests.PseudoTerminal(terminal));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-022")]
	public void EnvironmentAndCommandAndSubsystem_AreStrings()
	{
		SshRequest environment = SshSessionRequests.EnvironmentVariable("LANG", "C.UTF-8", wantReply: false);
		SshRequest command = SshSessionRequests.Command("ls -l; echo $HOME");
		SshRequest subsystem = SshSessionRequests.Subsystem("sftp");

		Assert.False(environment.WantReply);
		Assert.Equal(new PeerDataWriter().WriteString("LANG").WriteString("C.UTF-8").ToArray(), environment.Data.ToArray());
		Assert.Equal(new KeyValuePair<string, string>("LANG", "C.UTF-8"), SshSessionRequests.ParseEnvironmentVariable(environment));
		Assert.Equal(new PeerDataWriter().WriteString("ls -l; echo $HOME").ToArray(), command.Data.ToArray());
		Assert.Equal("ls -l; echo $HOME", SshSessionRequests.ParseCommand(command));
		Assert.Equal("sftp", SshSessionRequests.ParseSubsystem(subsystem));
		Assert.Equal(SshSessionRequestNames.SHELL, SshSessionRequests.Shell().Name);
		Assert.True(SshSessionRequests.Shell().Data.IsEmpty);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-014")]
	public void WindowChangeAndFlowControl_WantNoReply()
	{
		SshTerminalSize size = new(132, 43, 1024, 768);

		SshRequest change = SshSessionRequests.WindowChange(size);
		SshRequest flow = SshSessionRequests.FlowControl(clientCanFlowControl: true);

		Assert.False(change.WantReply);
		Assert.False(flow.WantReply);
		Assert.Equal(new PeerDataWriter().WriteUInt32(132).WriteUInt32(43).WriteUInt32(1024).WriteUInt32(768).ToArray(), change.Data.ToArray());
		Assert.Equal(size, SshSessionRequests.ParseWindowChange(change));
		Assert.True(SshSessionRequests.ParseFlowControl(flow));
	}

	[Theory]
	[InlineData(SshSignalNames.TERMINATE)]
	[InlineData("own@goldbull.test")]
	[Trait("Case", "TC-SESSION-026")]
	public void Signal_CarriesTheName(string name)
	{
		SshRequest signal = SshSessionRequests.Signal(name);

		Assert.False(signal.WantReply);
		Assert.Equal(new PeerDataWriter().WriteString(name).ToArray(), signal.Data.ToArray());
		Assert.Equal(name, SshSessionRequests.ParseSignal(signal));
	}

	[Theory]
	[InlineData("SIGTERM")]
	[InlineData("NOPE")]
	[InlineData("")]
	[Trait("Case", "TC-SESSION-027")]
	public void Signal_RefusesANameThatIsNeitherListedNorPrivate(string name) =>
		Assert.Throws<ArgumentException>(() => SshSessionRequests.Signal(name));

	[Fact]
	[Trait("Case", "TC-SESSION-029")]
	public void Exit_WithAStatus_IsExitStatus()
	{
		SshRequest request = SshSessionRequests.Exit(new SshSessionExit { ExitStatus = 3 });

		Assert.Equal(SshSessionRequestNames.EXIT_STATUS, request.Name);
		Assert.False(request.WantReply);
		Assert.Equal(new PeerDataWriter().WriteUInt32(3).ToArray(), request.Data.ToArray());
		Assert.Equal(3u, SshSessionRequests.ParseExit(request).ExitStatus);
		Assert.Null(SshSessionRequests.ParseExit(request).SignalName);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-030")]
	public void Exit_WithASignal_IsExitSignal()
	{
		SshRequest request = SshSessionRequests.Exit(new SshSessionExit { SignalName = SshSignalNames.KILL, CoreDumped = true, ErrorMessage = "killed" });

		Assert.Equal(SshSessionRequestNames.EXIT_SIGNAL, request.Name);
		Assert.Equal(new PeerDataWriter().WriteString("KILL").WriteByte(1).WriteString("killed").WriteString(string.Empty).ToArray(), request.Data.ToArray());
		SshSessionExit exit = SshSessionRequests.ParseExit(request);
		Assert.Null(exit.ExitStatus);
		Assert.Equal(SshSignalNames.KILL, exit.SignalName);
		Assert.True(exit.CoreDumped);
		Assert.Equal("killed", exit.ErrorMessage);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-029")]
	public void Exit_WithNeitherStatusNorSignal_IsRefused() =>
		Assert.Throws<ArgumentException>(() => SshSessionRequests.Exit(new SshSessionExit()));

	[Fact]
	[Trait("Case", "TC-SESSREQ-011")]
	public void Break_WritesMilliseconds()
	{
		SshRequest request = SshSessionRequests.Break(TimeSpan.FromMilliseconds(1500), wantReply: false);

		Assert.False(request.WantReply);
		Assert.Equal(new PeerDataWriter().WriteUInt32(1500).ToArray(), request.Data.ToArray());
		Assert.Throws<ArgumentOutOfRangeException>(() => SshSessionRequests.Break(TimeSpan.FromMilliseconds(-1)));
	}

	[Theory]
	[InlineData(SshSessionRequestNames.PSEUDO_TERMINAL)]
	[InlineData(SshSessionRequestNames.ENVIRONMENT)]
	[InlineData(SshSessionRequestNames.EXEC)]
	[InlineData(SshSessionRequestNames.SUBSYSTEM)]
	[InlineData(SshSessionRequestNames.WINDOW_CHANGE)]
	[InlineData(SshSessionRequestNames.FLOW_CONTROL)]
	[InlineData(SshSessionRequestNames.SIGNAL)]
	[InlineData(SshSessionRequestNames.EXIT_STATUS)]
	[InlineData(SshSessionRequestNames.EXIT_SIGNAL)]
	[InlineData(SshSessionRequestNames.BREAK)]
	[Trait("Case", "TC-SESSREQ-009")]
	public void DataThatEndsEarlyOrGoesOn_AndAnotherName_AreRefused(string name)
	{
		// A length that no data can satisfy, and a request of another kind.
		SshRequest truncated = new(name, new byte[] { 0, 0, 1 }, WantReply: false);
		SshRequest other = new("other@goldbull.test", default, WantReply: false);

		Assert.ThrowsAny<SshException>(() => Parse(name, truncated));
		Assert.ThrowsAny<SshException>(() => Parse(name, other));
		SshRequest longer = Valid(name) is { } valid ? valid with { Data = (byte[])[.. valid.Data.Span, 0] } : truncated;
		Assert.ThrowsAny<SshException>(() => Parse(name, longer));
	}

	private static SshRequest? Valid(string name) => name switch
	{
		SshSessionRequestNames.PSEUDO_TERMINAL => SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "x" }),
		SshSessionRequestNames.ENVIRONMENT => SshSessionRequests.EnvironmentVariable("A", "b"),
		SshSessionRequestNames.EXEC => SshSessionRequests.Command("c"),
		SshSessionRequestNames.SUBSYSTEM => SshSessionRequests.Subsystem("s"),
		SshSessionRequestNames.WINDOW_CHANGE => SshSessionRequests.WindowChange(new SshTerminalSize(1, 1)),
		SshSessionRequestNames.FLOW_CONTROL => SshSessionRequests.FlowControl(false),
		SshSessionRequestNames.SIGNAL => SshSessionRequests.Signal(SshSignalNames.HANG_UP),
		SshSessionRequestNames.EXIT_STATUS => SshSessionRequests.Exit(new SshSessionExit { ExitStatus = 0 }),
		SshSessionRequestNames.EXIT_SIGNAL => SshSessionRequests.Exit(new SshSessionExit { SignalName = SshSignalNames.HANG_UP }),
		SshSessionRequestNames.BREAK => SshSessionRequests.Break(TimeSpan.Zero),
		_ => null,
	};

	private static object Parse(string name, SshRequest request) => name switch
	{
		SshSessionRequestNames.PSEUDO_TERMINAL => SshSessionRequests.ParsePseudoTerminal(request),
		SshSessionRequestNames.ENVIRONMENT => SshSessionRequests.ParseEnvironmentVariable(request),
		SshSessionRequestNames.EXEC => SshSessionRequests.ParseCommand(request),
		SshSessionRequestNames.SUBSYSTEM => SshSessionRequests.ParseSubsystem(request),
		SshSessionRequestNames.WINDOW_CHANGE => SshSessionRequests.ParseWindowChange(request),
		SshSessionRequestNames.FLOW_CONTROL => SshSessionRequests.ParseFlowControl(request),
		SshSessionRequestNames.SIGNAL => SshSessionRequests.ParseSignal(request),
		SshSessionRequestNames.EXIT_STATUS or SshSessionRequestNames.EXIT_SIGNAL => SshSessionRequests.ParseExit(request),
		_ => SshSessionRequests.ParseBreak(request),
	};
}
