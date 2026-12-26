// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Agent;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.TestKit;
using GoldBull.Ssh.Tunnels.X11;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>Agent and X11 forwarding of a server with accounts: their endpoints are those of the account.</summary>
/// <remarks>Specification: RFC 9987 section 7; RFC 4254 section 6.3.</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class AgentX11Tests
{
	private const string OTHER = "goldbull-late";

	// Connects to the socket it is given and asks the agent for its identities; Socket is part of perl-base.
	private const string ASK =
		"use Socket; socket(my $s, PF_UNIX, SOCK_STREAM, 0) or die; connect($s, pack_sockaddr_un($ARGV[0])) or exit 13; "
		+ "syswrite($s, pack(q(NC), 1, 11)); read($s, my $r, 9) == 9 or exit 14; print q(reply ), unpack(q(x4C), $r), qq(\\n);";

	/// <summary>TC-ACCOUNTS-135: the agent socket belongs to the account, serves it, refuses another user and ends.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-135")]
	public async Task AgentX11_AgentSocket_IsTheAccountsAlone()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await StartAsync(allowed: true);
		ISshConnection connection = await UserSessions.LoginAsync(server);
		ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: token);
		ISshChannel again = await connection.OpenChannelAsync("session", cancellationToken: token);

		NoIdentities agent = new();
		Assert.True(await session.RequestAgentForwardingAsync(agent, token));
		// A session gets one endpoint of a kind, and another session its own.
		Assert.False(await session.SendRequestAsync(new SshRequest("auth-agent-req@openssh.com", default, WantReply: true), token));
		Assert.True(await again.RequestAgentForwardingAsync(agent, token));
		await again.DisposeAsync();
		string path;

		await using (ISshRemoteProgram program = await new SshSessionClient().StartCommandAsync(
			session,
			$"echo \"$SSH_AUTH_SOCK\"; perl -e '{ASK}' \"$SSH_AUTH_SOCK\"; cat >/dev/null",
			request: null,
			token))
		{
			using StreamReader output = new(program.Channel.Stream, leaveOpen: true);
			path = (await output.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(60), token))!;

			// SSH_AGENT_IDENTITIES_ANSWER, from the agent of the client.
			Assert.Equal("reply 12", await output.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(60), token));
			Assert.Equal(PamSessions.USER, await SftpSessions.OwnerAsync(path));
			Assert.Equal(PamSessions.USER, await SftpSessions.OwnerAsync(Path.GetDirectoryName(path)!));
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
			Assert.Equal(
				UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
				File.GetUnixFileMode(Path.GetDirectoryName(path)!));
			Assert.Equal(0, await ConnectAsAsync(PamSessions.USER, path));
			Assert.Equal(13, await ConnectAsAsync(OTHER, path));
		}

		await session.DisposeAsync();
		await WaitForAsync(() => Task.FromResult(!Directory.Exists(Path.GetDirectoryName(path))));
	}

	/// <summary>TC-ACCOUNTS-136: the X11 display listens as the account and ends with its session.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-136")]
	public async Task AgentX11_Display_IsTheAccounts()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await StartAsync(allowed: true);
		ISshConnection connection = await UserSessions.LoginAsync(server);
		ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: token);

		Assert.True(await session.RequestX11ForwardingAsync(new NoDisplay(), cancellationToken: token));
		int port;

		await using (ISshRemoteProgram program = await new SshSessionClient().StartCommandAsync(
			session,
			"echo \"$DISPLAY\"; cat >/dev/null",
			request: null,
			token))
		{
			using StreamReader output = new(program.Channel.Stream, leaveOpen: true);
			string display = (await output.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(60), token))!;
			Assert.StartsWith("127.0.0.1:", display, StringComparison.Ordinal);
			port = 6000 + int.Parse(display.Split(':', '.')[4], CultureInfo.InvariantCulture);

			Assert.Equal(await UserIdAsync(), await ListenerOwnerAsync(port));
		}

		await session.DisposeAsync();
		await WaitForAsync(async () => await ListenerOwnerAsync(port) is null);
	}

	/// <summary>TC-ACCOUNTS-137: the monitor refuses an endpoint that no forwarding policy grants.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-137")]
	public async Task AgentX11_WithoutAGrant_NothingIsMade()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await StartAsync(allowed: false);
		ISshConnection connection = await UserSessions.LoginAsync(server);
		await using ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: token);

		Assert.False(await session.RequestAgentForwardingAsync(new NoIdentities(), token));
		Assert.False(await session.RequestX11ForwardingAsync(new NoDisplay(), cancellationToken: token));
	}

	private static Task<LoginServer> StartAsync(bool allowed) => LoginServer.StartAsync(
		more: builder =>
		{
			builder.UseTerminalHandler("test");
			builder.ConfigureForwarding(forwarding =>
			{
				_ = forwarding.AddAgentForwarding("test");
				_ = forwarding.AddX11Forwarding("test");

				if (allowed)
				{
					_ = forwarding.AddForwardingPolicy("test", "all", new AllowAll());
				}
			});
		},
		childOptions: ["--endpoints"],
		client: static client => client.ConfigureForwarding(static forwarding =>
		{
			_ = forwarding.AddAgentForwarding("test");
			_ = forwarding.AddX11Forwarding("test");
		}));

	private static async Task<int> ConnectAsAsync(string user, string path)
	{
		using Process process = Process.Start(new ProcessStartInfo(
			"/usr/bin/setpriv",
			[$"--reuid={user}", $"--regid={user}", "--clear-groups", "/usr/bin/perl", "-e", ASK.Replace("read($s, my $r, 9) == 9 or exit 14;", "exit 0;", StringComparison.Ordinal), path])
		{
			RedirectStandardOutput = true,
		})!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken);

		return process.ExitCode;
	}

	private static async Task WaitForAsync(Func<Task<bool>> condition)
	{
		for (int i = 0; i < 400 && !await condition(); i++)
		{
			await Task.Delay(50, TestContext.Current.CancellationToken);
		}

		Assert.True(await condition());
	}

	private static async Task<string> UserIdAsync()
	{
		string[] lines = await File.ReadAllLinesAsync("/etc/passwd", TestContext.Current.CancellationToken);

		return lines.Select(static line => line.Split(':')).Single(static fields => fields[0] == PamSessions.USER)[2];
	}

	// The user id the system gives for a listening IPv4 socket, proc_pid_net_tcp(5); null when there is none.
	private static async Task<string?> ListenerOwnerAsync(int port)
	{
		foreach (string line in (await File.ReadAllLinesAsync("/proc/net/tcp", TestContext.Current.CancellationToken)).Skip(1))
		{
			string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

			if (fields[3] == "0A" && fields[1].EndsWith(string.Create(CultureInfo.InvariantCulture, $":{port:X4}"), StringComparison.Ordinal))
			{
				return fields[7];
			}
		}

		return null;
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
			// The length, then SSH_AGENTC_REQUEST_IDENTITIES; the answer names no identity.
			byte[] request = new byte[5];

			if (await agent.Stream.ReadAtLeastAsync(request, request.Length, throwOnEndOfStream: false) == request.Length)
			{
				await agent.Stream.WriteAsync(new byte[] { 0, 0, 0, 5, 12, 0, 0, 0, 0 });
				await agent.Stream.FlushAsync();
			}
		}
	}

	private sealed class NoDisplay : ISshX11Display
	{
		public string AuthenticationProtocol => "MIT-MAGIC-COOKIE-1";

		public ReadOnlyMemory<byte> Cookie { get; } = new byte[16];

		public int Screen => 0;

		public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) =>
			throw new IOException("There is no display.");
	}
}
