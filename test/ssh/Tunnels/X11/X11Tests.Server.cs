// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.Tunnels.X11.Doubles;

namespace GoldBull.Ssh.Tunnels.X11;

// The server's own display, and the client's way to a display of its own.
public sealed partial class X11Tests
{
	[Fact]
	[Trait("Case", "TC-X11-023")]
	public async Task ProgramThatUsesTheServersDisplay_ReachesTheClientsDisplay()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token, loopback: true);
		await using X11Client client = new(server.Connector);
		DisplayDouble display = new();
		(ISshServerSession session, _) = await StartShellAsync(server, client, display);
		SshX11ForwardedDisplay forwarded = session.Channel.GetX11Forwarding()!;
		string name = session.Environment["DISPLAY"];
		Assert.Equal(forwarded.Name, name);
		Assert.Equal(COOKIE_PROTOCOL, forwarded.AuthenticationProtocol);
		Assert.Equal(3u, forwarded.Screen);
		Assert.Matches(@"^127\.0\.0\.1:\d+\.3$", name);
		int number = int.Parse(name.AsSpan(10, name.LastIndexOf('.') - 10), System.Globalization.CultureInfo.InvariantCulture);
		Assert.InRange(number, 10, 1009);

		using Socket program = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		await program.ConnectAsync(new IPEndPoint(IPAddress.Loopback, 6000 + number), Token);
		await using NetworkStream stream = new(program);
		byte[] setup = Setup(bigEndian: false, forwarded.Cookie.ToArray());
		await WriteAsync(stream, setup);
		await using InMemoryCarrier far = await display.AcceptAsync(Token);

		Assert.Equal(Setup(bigEndian: false, DisplayDouble.RealCookie), await ReadAsync(far.Stream, setup.Length));
		await WriteAsync(far.Stream, "reply"u8.ToArray());
		Assert.Equal("reply"u8.ToArray(), await ReadAsync(stream, 5));
	}

	[Fact]
	[Trait("Case", "TC-X11-014")]
	public async Task ServerWithSingleConnection_StopsListeningAfterTheFirst()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token);
		await using X11Client client = new(server.Connector);
		DisplayDouble display = new();
		(ISshServerSession session, _) = await StartShellAsync(server, client, display, singleConnection: true);
		Assert.False(server.Listeners.Disposed.IsCompleted);

		await using InMemoryCarrier program = server.Listeners.Connect(new SshForwardingEndpoint("127.0.0.1", 40000));

		await server.Listeners.Disposed.WaitAsync(Token);
		byte[] setup = Setup(bigEndian: false, session.Channel.GetX11Forwarding()!.Cookie.ToArray());
		await WriteAsync(program.Stream, setup);
		await using InMemoryCarrier far = await display.AcceptAsync(Token);
		await ReadAsync(far.Stream, setup.Length);
	}

	[Fact]
	[Trait("Case", "TC-X11-022")]
	public async Task ClosedSession_StopsTheServersListener()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token);
		await using X11Client client = new(server.Connector);
		(_, ISshChannel channel) = await StartShellAsync(server, client, new DisplayDouble());

		await channel.DisposeAsync();

		await server.Listeners.Disposed.WaitAsync(Token);
	}

	[Theory]
	[InlineData(":0", 0, null)]
	[InlineData("unix:2.1", 1, null)]
	[InlineData("localhost:10.1", 1, null)]
	[InlineData("[::1]:3", 0, null)]
	[InlineData("", null, "display")]
	[InlineData("localhost", null, "display")]
	[InlineData(":-1", null, "display")]
	[InlineData(":59536", null, "display")]
	[InlineData(":1.2.3", null, "display")]
	[Trait("Case", "TC-X11-024")]
	public void DisplayName_IsReadOrRefused(string name, int? screen, string? refused)
	{
		if (refused is not null)
		{
			Assert.Throws<ArgumentException>(refused, () => new SshX11Display(name, DisplayDouble.RealCookie));

			return;
		}

		SshX11Display display = new(name, DisplayDouble.RealCookie);

		Assert.Equal(screen, display.Screen);
		Assert.Equal(COOKIE_PROTOCOL, display.AuthenticationProtocol);
		Assert.Equal(DisplayDouble.RealCookie, display.Cookie.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-X11-024")]
	public void EmptyCookie_IsRefused() =>
		Assert.Throws<ArgumentException>("cookie", () => new SshX11Display(":0", ReadOnlyMemory<byte>.Empty));

	[Fact]
	[Trait("Case", "TC-X11-024")]
	public async Task DisplayOfAHost_IsReachedByTcp()
	{
		using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		listener.Listen();
		int port = ((IPEndPoint)listener.LocalEndPoint!).Port;
		SshX11Display display = new($"127.0.0.1:{port - 6000}", DisplayDouble.RealCookie);

		await using ISshDuplex connection = await display.ConnectAsync(Token);

		using Socket accepted = await listener.AcceptAsync(Token);
		await WriteAsync(connection.Stream, [1, 2, 3]);
		await connection.CompleteWritesAsync(Token);
		await using NetworkStream stream = new(accepted);
		Assert.Equal([1, 2, 3], await ReadToEndAsync(stream));
	}

	[Theory]
	[InlineData("")]
	[InlineData("unix")]
	[Trait("Case", "TC-X11-024")]
	public async Task LocalDisplayOfWindows_IsReachedByLoopbackTcp(string host)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "A local display of Linux is reached by its socket.");
		using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		listener.Listen();
		int port = ((IPEndPoint)listener.LocalEndPoint!).Port;
		SshX11Display display = new($"{host}:{port - 6000}", DisplayDouble.RealCookie);

		await using ISshDuplex connection = await display.ConnectAsync(Token);

		using Socket accepted = await listener.AcceptAsync(Token);
		await WriteAsync(connection.Stream, [6, 7]);
		await using NetworkStream stream = new(accepted);
		Assert.Equal([6, 7], await ReadAsync(stream, 2));
	}

	// The socket belongs to the user the tests run as. A socket of another account cannot be made without a second
	// account, so the refusal of one has no test.
	[Fact]
	[Trait("Case", "TC-X11-027")]
	public async Task LocalDisplaySocketOfTheCurrentUser_IsReached()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A local display of Windows is reached by TCP.");
		DirectoryInfo folder = Directory.CreateTempSubdirectory("x11");

		try
		{
			using Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
			listener.Bind(new UnixDomainSocketEndPoint(Path.Combine(folder.FullName, "X7")));
			listener.Listen();
			SshX11Display display = new(":7", DisplayDouble.RealCookie) { SocketDirectory = folder.FullName };

			await using ISshDuplex connection = await display.ConnectAsync(Token);

			using Socket accepted = await listener.AcceptAsync(Token);
			await WriteAsync(connection.Stream, [4, 5]);
			await using NetworkStream stream = new(accepted);
			Assert.Equal([4, 5], await ReadAsync(stream, 2));
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	[Trait("Case", "TC-X11-025")]
	public async Task SecondDisplayOnOneConnection_IsNotAskedFor()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		(ISshConnection connection, _, _) = await ForwardAsync(host, client, new DisplayDouble());
		await using ISshChannel session = await OpenSessionAsync(connection);

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => session.RequestX11ForwardingAsync(new DisplayDouble(), cancellationToken: Token).AsTask());

		Assert.Single(host.Requests);
	}

	[Theory]
	[InlineData(64, 512, 65535u, true)]
	[InlineData(65, 16, 0u, false)]
	[InlineData(18, 513, 0u, false)]
	[InlineData(18, 16, 65536u, false)]
	[Trait("Case", "TC-X11-028")]
	public async Task RequestBeyondTheLimits_IsRefused(int nameLength, int cookieLength, uint screen, bool accepted)
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token);
		await using X11Client client = new(server.Connector, x11Forwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);
		await using ISshChannel session = await OpenSessionAsync(connection);
		byte[] data = new PeerDataWriter()
			.WriteBoolean(false)
			.WriteString(new string('a', nameLength))
			.WriteString(new string('b', 2 * cookieLength))
			.WriteUInt32(screen)
			.ToArray();

		Assert.Equal(accepted, await session.SendRequestAsync(new SshRequest("x11-req", data, WantReply: true), Token));
	}

	[Theory]
	[InlineData(512, true)]
	[InlineData(513, false)]
	[Trait("Case", "TC-X11-028")]
	public void CookieOfADisplay_IsAtMost512Octets(int length, bool accepted)
	{
		Exception? refused = Record.Exception(() => new SshX11Display(":0", new byte[length]));

		Assert.Equal(accepted, refused is null);
	}

	// The request has to be made before the shell is asked for.
	private async Task<(ISshServerSession Server, ISshChannel Client)> StartShellAsync(
		X11Server server,
		X11Client client,
		DisplayDouble display,
		bool singleConnection = false)
	{
		ISshConnection connection = await client.ConnectAsync(Token);
		ISshChannel channel = await OpenSessionAsync(connection);
		Assert.True(await channel.RequestX11ForwardingAsync(display, singleConnection, Token));
		await client.Sessions.StartShellAsync(channel, cancellationToken: Token);

		return (await server.Shell.SessionAsync(Token), channel);
	}
}
