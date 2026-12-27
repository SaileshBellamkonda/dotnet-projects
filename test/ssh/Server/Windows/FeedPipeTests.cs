// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Carriers;
using GoldBull.Ssh.Carriers.WebSocket;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.FrontEnd;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>The feed of a Windows server: who may open it, and a web front end that logs in through it.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("windows")]
public sealed class FeedPipeTests
{
	private const string FRONT_END = @"NT AUTHORITY\NetworkService";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-WINDOWS-012: a WebSocket front end running as its own account logs in through the feed pipe.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-012")]
	public async Task WebSocketFrontEnd_Login_RunsACommand()
	{
		WindowsSupport.SkipUnlessSystem();

		string feed = Feed();
		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		MemoryKeyStore authorized = new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey);
		await using ServerHost host = new(builder =>
		{
			builder.WithKeys(authorized);
			builder.Services.Configure<SshServerSeparationOptions>(static options =>
			{
				options.Enabled = true;
				options.Command = new SshNetworkCommand(WindowsSupport.Host, []);
			});
			builder.UseListener(ServerHost.OWNER, new SshFrontEndFeedListenerFactory(new SshFrontEndFeedOptions { SocketPath = feed, FrontEndAccount = FRONT_END }));
		});
		await host.StartServicesAsync(Token);
		using SafeAccessTokenHandle frontEnd = WindowsSupport.LogOnService("NetworkService");
		await using WebFrontEnd web = new(feed, frontEnd);
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(ServerHost.OWNER, web));
		client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ServerHost.OWNER, new MemoryKnownHosts(
			new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = host.HostKey })));
		await using ServiceProvider provider = services.BuildServiceProvider();

		await using ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example",
				Port = 22,
				UserName = FrontEndHarness.USER,
				Credentials = FrontEndHarness.Credentials(userKey),
			},
			Token);

		Assert.Equal(FrontEndHarness.COMMAND, await FrontEndHarness.RunAsync(connection, Token));
	}

	/// <summary>TC-WINDOWS-013: another account cannot open the feed, and the front end cannot make an instance of its own.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-013")]
	public async Task FeedPipe_OtherAccounts_AreRefused()
	{
		WindowsSupport.SkipUnlessSystem();

		string feed = Feed();
		SecurityIdentifier account = SshFrontEndFeedListenerFactory.FrontEndSid(FRONT_END);
		await using SshWindowsFrontEndListener listener = new(feed, account, maximum: 4, logger: null);
		using SafeAccessTokenHandle other = WindowsSupport.LogOnService("LocalService");
		using SafeAccessTokenHandle frontEnd = WindowsSupport.LogOnService("NetworkService");

		await WindowsIdentity.RunImpersonatedAsync(other, () => Assert.ThrowsAsync<IOException>(
			() => SshWindowsFeedConnector.ConnectAsync(feed, Token)));
		WindowsIdentity.RunImpersonated(frontEnd, () =>
		{
			SshWindowsSeparationNative.SecurityAttributes attributes = default;
			using SafePipeHandle second = SshWindowsSeparationNative.CreateNamedPipe(
				feed,
				SshWindowsSeparationNative.PIPE_ACCESS_DUPLEX,
				0,
				SshWindowsSeparationNative.PIPE_UNLIMITED_INSTANCES,
				0,
				0,
				0,
				in attributes);
			Assert.True(second.IsInvalid);
		});
	}

	/// <summary>TC-WINDOWS-014: a second server does not start on a name that is taken.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-WINDOWS-014")]
	public async Task FeedPipe_NameTaken_DoesNotStart()
	{
		WindowsSupport.SkipUnlessWindows();

		string feed = Feed();
		SecurityIdentifier account = SshFrontEndFeedListenerFactory.FrontEndSid(FRONT_END);
		await using SshWindowsFrontEndListener listener = new(feed, account, maximum: 1, logger: null);

		Assert.Throws<InvalidOperationException>(() => new SshWindowsFrontEndListener(feed, account, maximum: 1, logger: null));
	}

	/// <summary>TC-WINDOWS-015: an accepted connection is handed over once, and not after the server has used it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-WINDOWS-015")]
	public async Task FeedPipe_Accepted_IsHandedOverOnce()
	{
		WindowsSupport.SkipUnlessWindows();

		string feed = Feed();
		await using SshWindowsFrontEndListener listener = new(feed, SshFrontEndFeedListenerFactory.FrontEndSid(FRONT_END), maximum: 4, logger: null);

		(ISshCarrier carrier, SshFrontEndPipeCarrier pipe, IDisposable client) = await AcceptAsync(listener, feed);
		using (client)
		{
			await using (carrier)
			{
				using SafePipeHandle handle = pipe.Detach();
				Assert.Throws<IOException>(() => pipe.Detach());
			}
		}

		(carrier, pipe, client) = await AcceptAsync(listener, feed);
		using (client)
		{
			await using (carrier)
			{
				_ = carrier.Stream;
				Assert.Throws<IOException>(() => pipe.Detach());
			}
		}
	}

	/// <summary>TC-WINDOWS-016: an account that is of many, of the server or of the network processes is refused.</summary>
	[Fact]
	[Trait("Case", "TC-WINDOWS-016")]
	public void FrontEndAccount_SharedOrPrivileged_IsRefused()
	{
		WindowsSupport.SkipUnlessWindows();

		Assert.All(
			["", "no such account", @"NT AUTHORITY\SYSTEM", @"NT AUTHORITY\LocalService", "Everyone", @"BUILTIN\Users", @"BUILTIN\Administrators"],
			static account => Assert.Throws<InvalidOperationException>(() => SshFrontEndFeedListenerFactory.FrontEndSid(account)));
	}

	private static string Feed() => @"\\.\pipe\goldbull-ssh-test-" + Guid.NewGuid().ToString("N");

	// The test connects as its own account, which owns the pipe, as the handover itself does not depend on who connects.
	private static async Task<(ISshCarrier Carrier, SshFrontEndPipeCarrier Pipe, IDisposable Client)> AcceptAsync(SshWindowsFrontEndListener listener, string feed)
	{
		ValueTask<ISshCarrier> accepting = listener.AcceptAsync(Token);
		NamedPipeClientStream client = new(".", feed[SshWindowsFrontEndListener.PREFIX.Length..], PipeDirection.InOut, PipeOptions.Asynchronous);
		await client.ConnectAsync(Token);
		ISshCarrier carrier = await accepting;

		return (carrier, Assert.IsType<SshFrontEndPipeCarrier>(carrier), client);
	}
}

/// <summary>A front end that takes SSH over WebSocket and relays it to the feed as another account.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class WebFrontEnd(string feed, SafeAccessTokenHandle account) : ISshCarrierConnector, IAsyncDisposable
{
	private readonly List<Task> _relays = [];
	private readonly List<IDisposable> _held = [];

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
