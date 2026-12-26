// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Tunnels.Tcp;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>TCP forwarding of a server with accounts: its sockets are those of the account.</summary>
/// <remarks>Specification: RFC 4254 sections 7.1 and 7.2.</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class ForwardingIdentityTests
{
	// The states of /proc/net/tcp, proc_pid_net_tcp(5).
	private const string ESTABLISHED = "01";
	private const string LISTEN = "0A";

	/// <summary>TC-ACCOUNTS-131: the socket to a target belongs to the account and carries both directions.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-131")]
	public async Task ForwardingIdentity_Connect_IsTheAccounts()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		int port = ((IPEndPoint)target.LocalEndpoint).Port;
		await using LoginServer server = await StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		await using ISshForwardedConnection forwarded = await connection.OpenTcpConnectionAsync(
			new SshForwardingEndpoint("127.0.0.1", port),
			new SshForwardingEndpoint("127.0.0.1", 1),
			token);
		using TcpClient accepted = await target.AcceptTcpClientAsync(token);
		int from = ((IPEndPoint)accepted.Client.RemoteEndPoint!).Port;

		Assert.Equal(await UserIdAsync(), await OwnerAsync(from, ESTABLISHED, remote: port));
		await AssertCarriesAsync(forwarded.Stream, accepted.GetStream());
		await AssertCarriesAsync(accepted.GetStream(), forwarded.Stream);
	}

	/// <summary>TC-ACCOUNTS-132: a listener the client asks for belongs to the account and ends with the forwarding.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-132")]
	public async Task ForwardingIdentity_Listen_IsTheAccounts()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		await using LoginServer server = await StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 0),
			new SshForwardingEndpoint("127.0.0.1", ((IPEndPoint)target.LocalEndpoint).Port),
			token);
		int port = forwarding.Binding.Port;

		await using (forwarding)
		{
			Assert.Equal(await UserIdAsync(), await OwnerAsync(port, LISTEN));

			using TcpClient local = new();
			await local.ConnectAsync(IPAddress.Loopback, port, token);
			using TcpClient accepted = await target.AcceptTcpClientAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), token);
			await AssertCarriesAsync(local.GetStream(), accepted.GetStream());
			await AssertCarriesAsync(accepted.GetStream(), local.GetStream());
		}

		for (int i = 0; i < 200 && await OwnerAsync(port, LISTEN) is not null; i++)
		{
			await Task.Delay(50, token);
		}

		Assert.Null(await OwnerAsync(port, LISTEN));
	}

	/// <summary>TC-ACCOUNTS-133: a privileged port the rules allow is still refused by the system to the account.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-133")]
	public async Task ForwardingIdentity_PrivilegedPort_IsRefusedByTheSystem()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		// Without it the system would let anyone have the port, and nothing would be shown.
		Assert.Equal("1024", (await File.ReadAllTextAsync("/proc/sys/net/ipv4/ip_unprivileged_port_start", token)).Trim());
		await using LoginServer server = await StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		await Assert.ThrowsAsync<SshException>(async () => await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 987),
			new SshForwardingEndpoint("127.0.0.1", 1),
			token));
		Assert.Null(await OwnerAsync(987, LISTEN));
	}

	/// <summary>TC-ACCOUNTS-134: a connector that would work as the server stops the start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-134")]
	public async Task ForwardingIdentity_UnscopedConnector_StopsTheStart()
	{
		KeyHomes.SkipUnlessContainer();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => await LoginServer.StartAsync(
			more: static builder => builder.ConfigureForwarding(static forwarding =>
				forwarding.AddForwardingConnector("test", "own", static _ => new OwnConnector()))));

		Assert.Contains(nameof(OwnConnector), refused.Message, StringComparison.Ordinal);
	}

	private static Task<LoginServer> StartAsync() => LoginServer.StartAsync(
		more: static builder => builder.ConfigureForwarding(static forwarding =>
		{
			_ = forwarding.AddTcpForwarding("test", static options => options.PrivilegedPortUsers.Add(PamSessions.USER));
			_ = forwarding.AddForwardingPolicy("test", "all", new AllowAll());
		}),
		childOptions: ["--forwarding"],
		client: static client => client.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding("test")));

	// More than the window holds, so that the other side has to have taken what was sent.
	private static async Task AssertCarriesAsync(Stream from, Stream to)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		byte[] sent = new byte[1024 * 1024];
		System.Security.Cryptography.RandomNumberGenerator.Fill(sent);
		byte[] received = new byte[sent.Length];
		Task sending = Task.Run(
			async () =>
			{
				await from.WriteAsync(sent, token);
				await from.FlushAsync(token);
			},
			token);
		await to.ReadExactlyAsync(received, token).AsTask().WaitAsync(TimeSpan.FromSeconds(60), token);
		await sending;

		Assert.True(sent.AsSpan().SequenceEqual(received));
	}

	private static async Task<string> UserIdAsync()
	{
		string[] lines = await File.ReadAllLinesAsync("/etc/passwd", TestContext.Current.CancellationToken);

		return lines.Select(static line => line.Split(':')).Single(static fields => fields[0] == PamSessions.USER)[2];
	}

	// The user id the system gives for an IPv4 socket, proc_pid_net_tcp(5); null when there is none.
	private static async Task<string?> OwnerAsync(int local, string state, int? remote = null)
	{
		foreach (string line in (await File.ReadAllLinesAsync("/proc/net/tcp", TestContext.Current.CancellationToken)).Skip(1))
		{
			string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

			if (fields[3] == state && PortOf(fields[1]) == local && (remote is null || PortOf(fields[2]) == remote))
			{
				return fields[7];
			}
		}

		return null;
	}

	private static int PortOf(string address) =>
		int.Parse(address.AsSpan(address.IndexOf(':', StringComparison.Ordinal) + 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

	private sealed class AllowAll : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}

	private sealed class OwnConnector : ISshForwardingConnector
	{
		public string ProtocolName => "own";

		public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
