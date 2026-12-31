// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The terminal that the SSH transport asks the device for when it opens the shell: the terminal name, the width in characters and the height in rows of the request reach the device in the one
/// pseudo-terminal request, a connection without a shell sends none, and a request with an unusable terminal is refused before any connection is made.
/// </summary>
public sealed class SshTerminalRequestTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the terminals that are requested: the name, the width in characters and the height in rows.</summary>
	public static TheoryData<string, int, int> RequestedTerminals => new()
	{
		{ "xterm", 200, 50 },
		{ "vt100", 80, 24 },
		{ "vt100", 132, DeviceTransportRequest.DEFAULT_TERMINAL_ROWS },
		{ "vt100", DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, 30 },
		{ "ansi", DeviceTransportRequest.DEFAULT_TERMINAL_COLUMNS, DeviceTransportRequest.DEFAULT_TERMINAL_ROWS },
		{ "vt100", 1, 1 },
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

	private static DeviceTransportRequest Request(CarrierServer server, string terminalType, int columns, int rows, bool openShell = true) =>
		new()
		{
			Host = CarrierServer.HOST,
			Port = server.Port,
			DeviceType = "linux",
			Username = CarrierServerOptions.DEFAULT_USER,
			Password = CarrierServerOptions.DEFAULT_PASSWORD,
			ConnectionTimeout = TimeSpan.FromSeconds(20),
			SessionCloseTimeout = TimeSpan.FromSeconds(10),
			OpenShell = openShell,
			TerminalType = terminalType,
			TerminalColumns = columns,
			TerminalRows = rows,
		};

	[Fact]
	public async Task Connect_WithTheDefaultTerminal_AsksForTheDocumentedOne()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(server), Ct);

		Assert.True(await StreamReading.PollAsync(() => server.PtyRequests.Count > 0, TimeSpan.FromSeconds(10), Ct), "The device received no pseudo-terminal request.");
		Assert.Equal(["vt100 511x1000"], server.PtyRequests);
	}

	[Theory]
	[MemberData(nameof(RequestedTerminals))]
	public async Task Connect_WithAShell_AsksForTheRequestedTerminalInOnePseudoTerminalRequest(string terminalType, int columns, int rows)
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(Request(server, terminalType, columns, rows), Ct);

		Assert.True(await StreamReading.PollAsync(() => server.PtyRequests.Count > 0, TimeSpan.FromSeconds(10), Ct), "The device received no pseudo-terminal request.");
		Assert.Equal([string.Create(CultureInfo.InvariantCulture, $"{terminalType} {columns}x{rows}")], server.PtyRequests);
		Assert.Equal(1, server.ShellsOpened);
	}

	[Fact]
	public async Task Connect_WithoutAShell_SendsNoPseudoTerminalRequestWhateverTheTerminalFieldsSay()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(Request(server, "xterm", 200, 50, openShell: false), Ct);

		_ = Assert.IsType<SshChannelOnlyTransport>(transport);
		Assert.Empty(server.PtyRequests);
		Assert.Equal(0, server.ShellsOpened);
	}

	[Theory]
	[MemberData(nameof(UnusableTerminals))]
	public async Task Factory_WithAnUnusableTerminal_RefusesTheRequestBeforeConnecting(string terminalType, int columns, int rows)
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshTransportFactory factory = SshHarness.Factory(SshHarness.Pinned(server));

		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(async () => await factory.CreateAsync(Request(server, terminalType, columns, rows), Ct));

		Assert.Equal("request", failure.ParamName);
		Assert.Equal(0, server.AcceptedConnections);
	}
}
