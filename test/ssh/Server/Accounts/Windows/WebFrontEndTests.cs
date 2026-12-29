// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Carriers;
using GoldBull.Ssh.Carriers.WebSocket;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.FrontEnd;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>A Windows account logs in to a server behind a web front end, which runs as an account of its own.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsWebFrontEndTests
{
	// The front end has no right of an account: it carries bytes to the feed pipe, and the server logs the account in.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-198")]
	[SupportedOSPlatform("windows")]
	public async Task WebFrontEnd_Login_RunsACommandAsTheAccount()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		string feed = @"\\.\pipe\goldbull-ssh-test-" + Guid.NewGuid().ToString("N");
		Assert.True(
			SshWindowsSeparationNative.LogonUser(
				"NetworkService",
				"NT AUTHORITY",
				password: null,
				SshWindowsSeparationNative.LOGON32_LOGON_SERVICE,
				SshWindowsSeparationNative.LOGON32_PROVIDER_DEFAULT,
				out SafeAccessTokenHandle token));
		using SafeAccessTokenHandle frontEnd = token;
		await using Relaying web = new(feed, frontEnd);
		await using LoginServer server = await LoginServer.StartAsync(
			more: builder =>
			{
				_ = builder.UseTerminalHandler("test");
				builder.UseListener(
					"test",
					new SshFrontEndFeedListenerFactory(new SshFrontEndFeedOptions { SocketPath = feed, FrontEndAccount = @"NT AUTHORITY\NetworkService" }));
			},
			client: builder => builder.ConfigureTransport(transport => transport.UseCarrierConnector("test", web)));
		ISshConnection connection = (ISshConnection)await server.ExplainedAsync(() => server.PasswordAsync(account.Name, account.Password));

		string output = await WindowsTests.OutputAsync(server, connection, "whoami");

		Assert.EndsWith("\\" + account.Name, output.Trim(), StringComparison.OrdinalIgnoreCase);
		Assert.True(web.Connections == 1, $"The front end relayed {web.Connections} connections.");
	}

	// Takes SSH over WebSocket and relays it to the feed pipe as the account of the front end.
	[SupportedOSPlatform("windows")]
	private sealed class Relaying(string feed, SafeAccessTokenHandle account) : ISshCarrierConnector, IAsyncDisposable
	{
		private readonly List<Task> _relays = [];
		private readonly List<IDisposable> _held = [];

		public int Connections => _relays.Count;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carriers own the sockets, and the client disposes its carrier.")]
		public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
			listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
			listener.Listen();
			Socket near = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
			await near.ConnectAsync(listener.LocalEndPoint!, cancellationToken);
			Socket far = await listener.AcceptAsync(cancellationToken);
			WebSocket server = WebSocket.CreateFromStream(new NetworkStream(far, ownsSocket: true), isServer: true, SshWebSocketCarrier.SUB_PROTOCOL, TimeSpan.Zero);
			WebSocket client = WebSocket.CreateFromStream(new NetworkStream(near, ownsSocket: true), isServer: false, SshWebSocketCarrier.SUB_PROTOCOL, TimeSpan.Zero);
			SshFrontEndRelay relay = new(new SshFrontEndRelayOptions { SocketPath = feed });
			ISshCarrier carrier = new SshWebSocketCarrier(server, near.LocalEndPoint);
			_relays.Add(WindowsIdentity.RunImpersonatedAsync(account, () => relay.RelayAsync(carrier, CancellationToken.None)));
			_held.Add(server);

			return new SshWebSocketCarrier(client);
		}

		public async ValueTask DisposeAsync()
		{
			_held.ForEach(static held => held.Dispose());
			await Task.WhenAll(_relays).WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}
}
