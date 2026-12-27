// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Agent;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.Tunnels.Tcp;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the forwarding of a Windows login: its sockets and its agent pipe are those of the account.</summary>
/// <remarks>Specification: RFC 4254 sections 7.1 and 7.2; RFC 9987 section 7.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsForwardingTests
{
	private const string IMAGE = "GoldBull.Ssh.SeparationHost.exe";

	// The sockets of a connection and of a listener belong to a process that runs as the account, which netstat names.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-195")]
	[SupportedOSPlatform("windows")]
	public async Task Forwarding_SocketsAreThoseOfTheAccount()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		int port = ((IPEndPoint)target.LocalEndpoint).Port;
		await using LoginServer server = await StartAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);

		await using ISshForwardedConnection forwarded = await server.ExplainedAsync(async () => await connection.OpenTcpConnectionAsync(
			new SshForwardingEndpoint("127.0.0.1", port),
			new SshForwardingEndpoint("127.0.0.1", 1),
			token));
		using TcpClient accepted = await target.AcceptTcpClientAsync(token);
		int from = ((IPEndPoint)accepted.Client.RemoteEndPoint!).Port;

		Assert.Contains(SocketOwner(from, port), WindowsTests.ProcessesOf(account.Name, IMAGE));
		await CarriesAsync(forwarded.Stream, accepted.GetStream());
		await CarriesAsync(accepted.GetStream(), forwarded.Stream);

		SshTcpForwarding listening = await server.ExplainedAsync(async () => await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 0),
			new SshForwardingEndpoint("127.0.0.1", port),
			token));

		await using (listening)
		{
			Assert.Contains(SocketOwner(listening.Binding.Port, remote: 0), WindowsTests.ProcessesOf(account.Name, IMAGE));

			using TcpClient local = new();
			await local.ConnectAsync(IPAddress.Loopback, listening.Binding.Port, token);
			using TcpClient arrived = await target.AcceptTcpClientAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), token);
			await CarriesAsync(local.GetStream(), arrived.GetStream());
		}
	}

	// The pipe answers a program of the login and refuses one of another account.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-196")]
	[SupportedOSPlatform("windows")]
	public async Task Forwarding_AgentPipeIsTheAccountsAlone()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		using TestAccount other = TestAccount.Create();
		await using LoginServer server = await StartAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: token);
		Assert.True(await server.ExplainedAsync(async () => await session.RequestAgentForwardingAsync(new NoIdentities(), token)));

		await using ISshRemoteProgram program = await server.ExplainedAsync(async () => await new SshSessionClient().StartCommandAsync(
			session,
			Command("$env:SSH_AUTH_SOCK\n" + Ask("$env:SSH_AUTH_SOCK") + "\n$null = [Console]::In.ReadLine()"),
			request: null,
			token));
		using StreamReader output = new(program.Channel.Stream, leaveOpen: true);
		string pipe = await LineAsync(output);

		Assert.StartsWith(@"\\.\pipe\sshagent", pipe, StringComparison.Ordinal);
		// SSH_AGENT_IDENTITIES_ANSWER, from the agent of the client.
		Assert.Equal("reply 12", await LineAsync(output));

		ISshConnection stranger = (ISshConnection)await server.PasswordAsync(other.Name, other.Password);
		string refused = await WindowsTests.OutputAsync(server, stranger, Command(Ask("'" + pipe + "'")));

		Assert.Equal("refused UnauthorizedAccessException", refused.Trim());
	}

	// Asks the agent of the pipe for its identities and says the kind of the answer, or why the pipe did not open.
	private static string Ask(string pipe) => $$"""
		try {
			$p = New-Object System.IO.Pipes.NamedPipeClientStream('.', ({{pipe}}).Substring(9), 'InOut')
			$p.Connect(30000)
			$p.Write([byte[]](0,0,0,1,11), 0, 5)
			$p.Flush()
			$r = New-Object byte[] 5
			$n = 0
			while ($n -lt 5) { $read = $p.Read($r, $n, 5 - $n); if ($read -eq 0) { break }; $n += $read }
			"reply $($r[4])"
		} catch {
			"refused $($_.Exception.GetBaseException().GetType().Name)"
		}
		""";

	// Encoded, so that no shell on the way reads any of it.
	private static string Command(string script) =>
		"powershell.exe -NoProfile -NonInteractive -OutputFormat Text -EncodedCommand "
		+ Convert.ToBase64String(Encoding.Unicode.GetBytes("$ProgressPreference = 'SilentlyContinue'\n" + script));

	private static async Task<string> LineAsync(StreamReader output) =>
		await output.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(120))
			?? throw new InvalidOperationException("The program ended early.");

	private static Task<LoginServer> StartAsync() => LoginServer.StartAsync(
		more: static builder =>
		{
			_ = builder.UseTerminalHandler("test");
			builder.ConfigureForwarding(static forwarding =>
			{
				_ = forwarding.AddTcpForwarding("test");
				_ = forwarding.AddAgentForwarding("test");
				// The network process registers it with the agent's, and the two have to match.
				_ = forwarding.AddX11Forwarding("test");
				_ = forwarding.AddForwardingPolicy("test", "all", new AllowAll());
			});
		},
		childOptions: ["--forwarding", "--endpoints"],
		client: static client => client.ConfigureForwarding(static forwarding =>
		{
			_ = forwarding.AddTcpForwarding("test");
			_ = forwarding.AddAgentForwarding("test");
		}));

	// The process of the TCP socket from a local port to a remote one; zero as the remote port names a listener.
	private static int SocketOwner(int local, int remote)
	{
		ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "netstat.exe"), ["-ano", "-p", "TCP"])
		{
			RedirectStandardOutput = true,
		};
		using Process process = Process.Start(start)!;
		string listed = process.StandardOutput.ReadToEnd();
		process.WaitForExit();

		// Protocol, local address, foreign address, state, process id.
		string[][] found = [.. listed.Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			.Where(fields => fields is ["TCP", var from, var to, _, _]
				&& from == $"127.0.0.1:{local}"
				&& to == (remote == 0 ? "0.0.0.0:0" : $"127.0.0.1:{remote}"))];
		Assert.True(found.Length == 1, $"netstat.exe shows {found.Length} sockets from port {local} to port {remote}.");

		return int.Parse(found[0][4], System.Globalization.CultureInfo.InvariantCulture);
	}

	// More than the window holds, so that the other side has to have taken what was sent.
	private static async Task CarriesAsync(Stream from, Stream to)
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

		Assert.Equal(sent, received);
	}

	private sealed class AllowAll : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}

	// The agent of the client: it holds no identity, and answers one request for its identities.
	private sealed class NoIdentities : ISshAgentConnector
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes of its end.")]
		public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
		{
			(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
			_ = AnswerAsync(far);

			return ValueTask.FromResult<ISshDuplex>(near);
		}

		private static async Task AnswerAsync(InMemoryCarrier agent)
		{
			byte[] request = new byte[5];

			if (await agent.Stream.ReadAtLeastAsync(request, request.Length, throwOnEndOfStream: false) == request.Length)
			{
				await agent.Stream.WriteAsync(new byte[] { 0, 0, 0, 5, 12, 0, 0, 0, 0 });
				await agent.Stream.FlushAsync();
			}
		}
	}
}
