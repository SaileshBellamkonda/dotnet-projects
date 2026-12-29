// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A client connected to a server that serves sessions with a program of the test.</summary>
internal sealed class SessionFixture : IAsyncDisposable
{
	private readonly TestServer _server;
	private readonly TestClient _client;

	private SessionFixture(ProgramDouble program)
	{
		_server = new TestServer { ConfigureConnection = program.Configure };
		_client = new TestClient(_server.Connector);
		Program = program;
	}

	public ProgramDouble Program { get; }

	/// <summary>Gets the connection of the client.</summary>
	public ISshConnection Connection { get; private set; } = null!;

	/// <summary>Gets the connection as the server sees it.</summary>
	public ISshConnection ServerConnection { get; private set; } = null!;

	public static async Task<SessionFixture> StartAsync(CancellationToken cancellationToken, ProgramDouble? program = null)
	{
		SessionFixture fixture = new(program ?? new ProgramDouble());
		Task<SshConnection> serving = fixture._server.AcceptAsync(cancellationToken);
		SshConnectionIdentity identity = TestClient.Identity(fixture._server, new PasswordMethod(TestServer.PASSWORD));
		fixture.Connection = await fixture._client.ConnectAsync(identity, cancellationToken);
		fixture.ServerConnection = await serving;

		return fixture;
	}

	/// <summary>Opens a session channel and returns both of its ends; the connections close what is left open.</summary>
	public async Task<(ISshChannel Client, ISshChannel Server)> OpenSessionAsync(CancellationToken cancellationToken)
	{
		ISshChannel channel = await Connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, cancellationToken);

		return (channel, await Program.NextChannelAsync(cancellationToken));
	}

	/// <summary>Sends an <c>exit-status</c> request as the program (RFC 4254 section 6.10).</summary>
	public static async Task ExitWithStatusAsync(ISshChannel server, uint status, CancellationToken cancellationToken) =>
		await server.SendRequestAsync(
			new SshRequest(SshSessionRequestNames.EXIT_STATUS, new PeerDataWriter().WriteUInt32(status).ToArray(), WantReply: false),
			cancellationToken);

	/// <summary>Sends an <c>exit-signal</c> request as the program (RFC 4254 section 6.10).</summary>
	public static async Task ExitWithSignalAsync(ISshChannel server, string signalName, bool coreDumped, string message, CancellationToken cancellationToken) =>
		await server.SendRequestAsync(
			new SshRequest(
				SshSessionRequestNames.EXIT_SIGNAL,
				new PeerDataWriter().WriteString(signalName).WriteBoolean(coreDumped).WriteString(message).WriteString(string.Empty).ToArray(),
				WantReply: false),
			cancellationToken);

	/// <summary>Reads exactly as many bytes as the text has and returns them as text.</summary>
	public static async Task<string> ReadTextAsync(Stream stream, string expected, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[Encoding.UTF8.GetByteCount(expected)];
		await stream.ReadExactlyAsync(buffer, cancellationToken);

		return Encoding.UTF8.GetString(buffer);
	}

	public async ValueTask DisposeAsync()
	{
		await _client.DisposeAsync();
		await _server.DisposeAsync();
	}
}
