// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.Tunnels.X11;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>
/// X11 forwarding of a Windows login, with PowerShell as the X program: it reads the authority file and sends the first
/// message of an X client, and no X server is needed.
/// </summary>
/// <remarks>Specification: RFC 4254 section 6.3; X Window System Protocol, "Connection Setup".</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsX11ForwardingTests
{
	private const string IMAGE = "GoldBull.Ssh.SeparationHost.exe";

	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-206")]
	[SupportedOSPlatform("windows")]
	public async Task X11_DisplayIsTheAccountsAlone_AndItsPortIsHeld()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		using TestAccount other = TestAccount.Create();
		await using LoginServer server = await StartAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: token);
		RecordingDisplay real = new();
		Assert.True(await server.ExplainedAsync(async () => await session.RequestX11ForwardingAsync(real, cancellationToken: token)));
		int port;
		string file;
		byte[] cookie;

		await using (ISshRemoteProgram program = await server.ExplainedAsync(async () => await new SshSessionClient().StartCommandAsync(
			session,
			Command("""
				$env:DISPLAY
				$env:XAUTHORITY
				$b = [IO.File]::ReadAllBytes($env:XAUTHORITY)
				$cookie = [byte[]]$b[($b.Length - 16)..($b.Length - 1)]
				[BitConverter]::ToString($cookie).Replace('-', '')
				""" + "\n" + Draw("6000 + [int]($env:DISPLAY.Split(':')[1].Split('.')[0])", "$cookie") + "\n$null = [Console]::In.ReadLine()"),
			request: null,
			token)))
		{
			using StreamReader output = new(program.Channel.Stream, leaveOpen: true);
			string display = await LineAsync(output);
			Assert.StartsWith("127.0.0.1:", display, StringComparison.Ordinal);
			port = 6000 + int.Parse(display.Split(':', '.')[4], CultureInfo.InvariantCulture);
			file = await LineAsync(output);
			cookie = Convert.FromHexString(await LineAsync(output));

			// The program reached the client's display, which got the setup with its own cookie.
			Assert.Equal("answered 4", await LineAsync(output));
			Assert.Equal(Setup(real.Cookie.ToArray()), await real.Received.WaitAsync(TimeSpan.FromSeconds(60), token));
			Assert.Contains(ListenerOwner(port), WindowsTests.ProcessesOf(account.Name, IMAGE));

			// Another account has the port and, here, even the cookie: it gets neither the display nor the file.
			ISshConnection stranger = (ISshConnection)await server.PasswordAsync(other.Name, other.Password);
			string refused = await WindowsTests.OutputAsync(server, stranger, Command(Draw(
				port.ToString(CultureInfo.InvariantCulture),
				"([byte[]](" + string.Join(',', cookie) + "))")));
			Assert.Equal("answered 0", refused.Trim());
			string read = await WindowsTests.OutputAsync(server, stranger, Command($$"""
				try { $null = [IO.File]::ReadAllBytes('{{file}}'); 'read' } catch { "refused $($_.Exception.GetBaseException().GetType().Name)" }
				"""));
			Assert.Equal("refused UnauthorizedAccessException", read.Trim());

			// Nor does the system, which runs this test.
			Assert.Equal(0, await AnsweredAsync(port, cookie));
			Assert.Equal(1, real.Connections);
		}

		await session.DisposeAsync();
		await WindowsTests.UntilAsync(() => !Directory.Exists(Path.GetDirectoryName(file)), "The authority folder is still there.");

		// The display is over and its port still the account's, so that nobody else can take its place.
		Assert.Contains(ListenerOwner(port), WindowsTests.ProcessesOf(account.Name, IMAGE));
		Assert.Equal(0, await AnsweredAsync(port, cookie));

		await connection.DisposeAsync();
		await WindowsTests.UntilAsync(
			() => !IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(one => one.Port == port),
			"The port of the display is still bound.");
	}

	private static Task<LoginServer> StartAsync() => LoginServer.StartAsync(
		more: static builder =>
		{
			_ = builder.UseTerminalHandler("test");
			builder.ConfigureForwarding(static forwarding =>
			{
				_ = forwarding.AddAgentForwarding("test");
				_ = forwarding.AddX11Forwarding("test");
				_ = forwarding.AddForwardingPolicy("test", "all", new AllowAll());
			});
		},
		childOptions: ["--forwarding", "--endpoints"],
		client: static client => client.ConfigureForwarding(static forwarding => _ = forwarding.AddX11Forwarding("test")));

	// Connects to the display, sends the setup with a cookie and says how much of an answer came.
	private static string Draw(string port, string cookie) => $$"""
		$n = 0
		try {
			$c = New-Object Net.Sockets.TcpClient('127.0.0.1', ({{port}}))
			$s = $c.GetStream()
			$s.ReadTimeout = 60000
			$m = New-Object byte[] 48
			$m[0] = 0x6C; $m[2] = 11; $m[6] = 18; $m[8] = 16
			[Text.Encoding]::ASCII.GetBytes('MIT-MAGIC-COOKIE-1').CopyTo($m, 12)
			([byte[]]{{cookie}}).CopyTo($m, 32)
			$s.Write($m, 0, 48)
			$r = New-Object byte[] 4
			while ($n -lt 4) { $read = $s.Read($r, $n, 4 - $n); if ($read -eq 0) { break }; $n += $read }
		} catch { }
		"answered $n"
		""";

	// The setup of a client of the X protocol, X Window System Protocol, "Connection Setup".
	private static byte[] Setup(byte[] cookie)
	{
		byte[] setup = new byte[48];
		setup[0] = 0x6C;
		setup[2] = 11;
		setup[6] = 18;
		setup[8] = 16;
		"MIT-MAGIC-COOKIE-1"u8.CopyTo(setup.AsSpan(12));
		cookie.CopyTo(setup.AsSpan(32));

		return setup;
	}

	private static async Task<int> AnsweredAsync(int port, byte[] cookie)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		using TcpClient client = new();
		await client.ConnectAsync(IPAddress.Loopback, port, token);

		try
		{
			await client.GetStream().WriteAsync(Setup(cookie), token);

			return await client.GetStream().ReadAsync(new byte[1], token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), token);
		}
		catch (IOException)
		{
			return 0;
		}
	}

	// The process that listens on a port of the loopback address, as netstat.exe names it.
	private static int ListenerOwner(int port)
	{
		System.Diagnostics.ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "netstat.exe"), ["-ano", "-p", "TCP"])
		{
			RedirectStandardOutput = true,
		};
		using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!;
		string listed = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		string[][] found = [.. listed.Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			.Where(fields => fields is ["TCP", var from, "0.0.0.0:0", _, _] && from == $"127.0.0.1:{port}")];
		Assert.True(found.Length == 1, $"netstat.exe shows {found.Length} listeners on port {port}.");

		return int.Parse(found[0][4], CultureInfo.InvariantCulture);
	}

	// Encoded, so that no shell on the way reads any of it.
	private static string Command(string script) =>
		"powershell.exe -NoProfile -NonInteractive -OutputFormat Text -EncodedCommand "
		+ Convert.ToBase64String(Encoding.Unicode.GetBytes("$ProgressPreference = 'SilentlyContinue'\n" + script));

	private static async Task<string> LineAsync(StreamReader output) =>
		await output.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(120))
			?? throw new InvalidOperationException("The program ended early.");

	private sealed class AllowAll : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}

	// The display of the client, which keeps the setup it is sent and answers it.
	private sealed class RecordingDisplay : ISshX11Display
	{
		private readonly TaskCompletionSource<byte[]> _received = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _connections;

		public string AuthenticationProtocol => "MIT-MAGIC-COOKIE-1";

		public ReadOnlyMemory<byte> Cookie { get; } = RandomNumberGenerator.GetBytes(16);

		public int Screen => 0;

		public int Connections => Volatile.Read(ref _connections);

		public Task<byte[]> Received => _received.Task;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes of its end.")]
		public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _connections);
			(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
			_ = AnswerAsync(far);

			return ValueTask.FromResult<ISshDuplex>(near);
		}

		private async Task AnswerAsync(InMemoryCarrier display)
		{
			byte[] setup = new byte[48];

			if (await display.Stream.ReadAtLeastAsync(setup, setup.Length, throwOnEndOfStream: false) == setup.Length)
			{
				_ = _received.TrySetResult(setup);
				await display.Stream.WriteAsync(new byte[] { 1, 2, 3, 4 });
				await display.Stream.FlushAsync();
			}
		}
	}
}
