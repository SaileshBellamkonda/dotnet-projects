// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// What the Telnet transport does with the terminal of its request: nothing on the wire. The terminal name and the size are accepted, but every option that could carry them is refused whatever their values
/// are, and a request with an unusable terminal is refused before a socket is opened.
/// </summary>
public sealed class TelnetTerminalNegotiationTests
{
	private const byte IAC = TelnetCodec.IAC;

	private const byte ECHO = 1;

	private const byte SUPPRESS_GO_AHEAD = 3;

	private const byte TERMINAL_TYPE = 24;

	private const byte WINDOW_SIZE = 31;

	private const byte TERMINAL_SPEED = 32;

	private const byte X_DISPLAY_LOCATION = 35;

	private const byte NEW_ENVIRONMENT = 39;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the terminals that are requested: the name, the width in characters and the height in rows.</summary>
	public static TheoryData<string, int, int> RequestedTerminals => new()
	{
		{ DeviceTransportRequest.DEFAULT_TERMINAL_TYPE, DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, DeviceTransportRequest.DEFAULT_TERMINAL_ROWS },
		{ "xterm", 200, 50 },
		{ "vt100", 65535, 65535 },
	};

	/// <summary>Gets the terminals that a request must not carry: the name, the width in characters and the height in rows.</summary>
	public static TheoryData<string, int, int> UnusableTerminals => new()
	{
		{ "vt100", 0, DeviceTransportRequest.DEFAULT_TERMINAL_ROWS },
		{ "vt100", DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, -1 },
		{ " ", DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, DeviceTransportRequest.DEFAULT_TERMINAL_ROWS },
		{ string.Empty, DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, DeviceTransportRequest.DEFAULT_TERMINAL_ROWS },
	};

	private static DeviceTransportRequest Request(int port, string terminalType, int columns, int rows) =>
		new()
		{
			Host = "127.0.0.1",
			Port = port,
			DeviceType = "cisco_ios",
			ConnectionTimeout = TimeSpan.FromSeconds(10),
			SessionCloseTimeout = TimeSpan.FromSeconds(5),
			TerminalType = terminalType,
			TerminalColumns = columns,
			TerminalRows = rows,
		};

	[Theory]
	[MemberData(nameof(RequestedTerminals))]
	public async Task Negotiation_WhateverTheTerminalOfTheRequest_RefusesEveryOptionAndSendsNoSubnegotiation(string terminalType, int columns, int rows)
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, Request(device.Port, terminalType, columns, rows), Ct);
		NetworkStream server = session.Server;
		byte[] offers =
		[
			IAC, TelnetCodec.DO, WINDOW_SIZE,
			IAC, TelnetCodec.DO, TERMINAL_TYPE,
			IAC, TelnetCodec.DO, TERMINAL_SPEED,
			IAC, TelnetCodec.DO, X_DISPLAY_LOCATION,
			IAC, TelnetCodec.DO, NEW_ENVIRONMENT,
			IAC, TelnetCodec.DO, ECHO,
			IAC, TelnetCodec.DO, SUPPRESS_GO_AHEAD,
			IAC, TelnetCodec.WILL, ECHO,
			IAC, TelnetCodec.WILL, SUPPRESS_GO_AHEAD,
		];
		byte[] expectedReplies =
		[
			IAC, TelnetCodec.WONT, WINDOW_SIZE,
			IAC, TelnetCodec.WONT, TERMINAL_TYPE,
			IAC, TelnetCodec.WONT, TERMINAL_SPEED,
			IAC, TelnetCodec.WONT, X_DISPLAY_LOCATION,
			IAC, TelnetCodec.WONT, NEW_ENVIRONMENT,
			IAC, TelnetCodec.WONT, ECHO,
			IAC, TelnetCodec.WONT, SUPPRESS_GO_AHEAD,
			IAC, TelnetCodec.DONT, ECHO,
			IAC, TelnetCodec.DONT, SUPPRESS_GO_AHEAD,
		];

		await server.WriteAsync(offers, Ct);
		byte[] replies = await LoopbackDevice.ReadExactlyAsync(server, expectedReplies.Length, Ct);
		byte[] more = await LoopbackDevice.ReadWithinAsync(server, TimeSpan.FromMilliseconds(500), Ct);

		Assert.Equal(expectedReplies, replies);
		Assert.Empty(more);
	}

	[Theory]
	[MemberData(nameof(UnusableTerminals))]
	public async Task Factory_WithAnUnusableTerminal_RefusesTheRequestBeforeASocketIsOpened(string terminalType, int columns, int rows)
	{
		await using LoopbackDevice device = new();
		DeviceTransportRequest invalid = Request(device.Port, terminalType, columns, rows);

		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(async () => await TelnetHarness.AllowedFactory().CreateAsync(invalid, Ct));

		Assert.Equal("request", failure.ParamName);
		Assert.False(device.HasPendingConnection);
	}
}
