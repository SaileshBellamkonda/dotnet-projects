// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

using GoldBull.Apps.Cli.Ssh.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>The <c>serve</c> command, with a client of the libraries over TCP.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerCommandTests : IDisposable
{
	private const string LISTENING = "listening on ";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestFolder _folder = new();
	private readonly byte[] _userKey;

	public ServerCommandTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		TestKeys.Write(_folder["host_key"]);
		_userKey = TestKeys.Write(_folder["user_key"]);
		WriteKeyStore(_folder["alice.keys"], _userKey);
	}

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CLI-019")]
	public async Task UserWithNothingAllowed_LogsIn_AndEveryRequestIsRefused()
	{
		await using Server server = await StartAsync(Configuration());
		await using ServiceProvider clients = ClientServices();
		using ECDsa key = ECDsa.Create();
		key.ImportFromPem(await File.ReadAllTextAsync(_folder["user_key"], Token));
		using SshEcdsaPrivateKey signer = new(key);
		await using ISshConnection connection = await ConnectAsync(clients, server.Port, signer);
		ISshSessionClient sessions = clients.GetRequiredService<ISshSessionClient>();

		await AssertRefusedAsync(connection, async channel => await sessions.StartShellAsync(channel, cancellationToken: Token), "shell", ReadOnlyMemory<byte>.Empty);
		await AssertRefusedAsync(
			connection,
			async channel => await sessions.StartCommandAsync(channel, "id", cancellationToken: Token),
			"exec",
			new PeerDataWriter().WriteString("id").ToArray());
		await AssertRefusedAsync(
			connection,
			async channel => await sessions.StartSubsystemAsync(channel, "sftp", Token),
			"subsystem",
			new PeerDataWriter().WriteString("sftp").ToArray());
		byte[] listen = new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32(0).ToArray();
		SshRequestReply forwarded = await connection.SendGlobalRequestAsync(new SshRequest("tcpip-forward", listen, WantReply: true), Token);
		Assert.False(forwarded.Succeeded);
		byte[] target = new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32(80).WriteString("127.0.0.1").WriteUInt32(4000).ToArray();
		SshChannelOpenException prohibited = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync("direct-tcpip", new SshChannelOptions { Data = target }, Token).AsTask());
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, prohibited.FailureReason);
	}

	[Fact]
	[Trait("Case", "TC-CLI-020")]
	public async Task NoListenAddress_MeansLoopbackOnly()
	{
		await using Server server = await StartAsync(Configuration(listen: null));

		Assert.NotEmpty(server.Addresses);
		Assert.All(server.Addresses, static address => Assert.True(IPAddress.IsLoopback(address.Address), address.ToString()));
	}

	[Fact]
	[Trait("Case", "TC-CLI-020")]
	public async Task LeftOutSettings_HaveTheDocumentedDefaults()
	{
		string path = _folder["server.json"];
		await File.WriteAllTextAsync(path, """{ "hostKeys": ["host_key"] }""", Token);

		ServerConfiguration configuration = await ServerConfiguration.LoadAsync(path, Token);

		Assert.Equal(2222, configuration.Port);
		Assert.Empty(configuration.Users);
		Assert.All(configuration.Addresses, static address => Assert.True(IPAddress.IsLoopback(address)));
	}

	[Fact]
	[Trait("Case", "TC-CLI-026")]
	public async Task UserWithSftpExecAndForwarding_GetsThem_AndListensOnLoopbackOnly()
	{
		Directory.CreateDirectory(_folder["files"]);
		await File.WriteAllTextAsync(_folder["up"], "content", Token);
		await using Server server = await StartAsync(Configuration(allowed: true));
		Assert.Equal(0, await new Terminal().RunAsync(
			Token, "add-host", $"127.0.0.1:{server.Port}", "--fingerprint", HostFingerprint(), "--known-hosts", _folder["known_hosts"]));
		string[] options = ["--identity", _folder["user_key"], "--known-hosts", _folder["known_hosts"]];
		string destination = $"alice@127.0.0.1:{server.Port}";

		int up = await new Terminal().RunAsync(Token, ["sftp", "put", destination, _folder["up"], "/stored", .. options]);
		int down = await new Terminal().RunAsync(Token, ["sftp", "get", destination, "/stored", _folder["down"], .. options]);

		Assert.Equal((0, 0), (up, down));
		Assert.Equal("content", await File.ReadAllTextAsync(Path.Combine(_folder["files"], "stored"), Token));
		await using ServiceProvider clients = ClientServices();
		using ECDsa key = ECDsa.Create();
		key.ImportFromPem(await File.ReadAllTextAsync(_folder["user_key"], Token));
		using SshEcdsaPrivateKey signer = new(key);
		await using ISshConnection connection = await ConnectAsync(clients, server.Port, signer);
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		byte[] open = new PeerDataWriter()
			.WriteString("127.0.0.1").WriteUInt32((uint)((IPEndPoint)target.LocalEndpoint).Port).WriteString("127.0.0.1").WriteUInt32(4000).ToArray();
		await using ISshChannel forwarded = await connection.OpenChannelAsync("direct-tcpip", new SshChannelOptions { Data = open }, Token);
		Assert.True(await ListenAsync(connection, "127.0.0.1"));
		Assert.False(await ListenAsync(connection, "0.0.0.0"));
		await using ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram program = await clients.GetRequiredService<ISshSessionClient>()
			.StartCommandAsync(session, "exit 7", cancellationToken: Token);
		Assert.Equal(7U, (await program.Completion.WaitAsync(Token)).ExitStatus);
	}

	[Theory]
	[InlineData(null, "absent.json")]
	[InlineData("{ not json", "server.json")]
	[InlineData("""{ "port": 0, "hostKeys": ["host_key"], "users": [], "colour": "red" }""", "colour")]
	[InlineData("""{ "port": 0, "hostKeys": ["no_such_key"], "users": [] }""", "no_such_key")]
	[Trait("Case", "TC-CLI-021")]
	public async Task BadConfiguration_IsNamed_AndNoPortIsOpened(string? content, string named)
	{
		string path = _folder[content is null ? "absent.json" : "server.json"];

		if (content is not null)
		{
			await File.WriteAllTextAsync(path, content, Token);
		}

		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, "serve", "--config", path);

		Assert.Equal(2, code);
		Assert.Contains(named, terminal.Errors, StringComparison.Ordinal);
		Assert.DoesNotContain(LISTENING, terminal.Output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("legacyAlgorithms")]
	[InlineData("noAuthentication")]
	[Trait("Case", "TC-CLI-022")]
	public async Task WeakSetting_NeedsTheOptionThatAcceptsIt(string setting)
	{
		string configuration = Configuration(legacy: setting == "legacyAlgorithms", noAuthentication: setting == "noAuthentication");
		await File.WriteAllTextAsync(_folder["server.json"], configuration, Token);
		Terminal refused = new();

		int code = await refused.RunAsync(Token, "serve", "--config", _folder["server.json"]);

		Assert.Equal(2, code);
		Assert.Contains(setting, refused.Errors, StringComparison.Ordinal);
		await using Server server = await StartAsync(configuration, "--accept-weak");
		Assert.Contains("warning", server.Terminal.Errors, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-CLI-023")]
	public async Task Interrupt_DisconnectsTheSessions_AndExitsWithSuccess()
	{
		await using Server server = await StartAsync(Configuration());
		await using ServiceProvider clients = ClientServices();
		using ECDsa key = ECDsa.Create();
		key.ImportFromPem(await File.ReadAllTextAsync(_folder["user_key"], Token));
		using SshEcdsaPrivateKey signer = new(key);
		await using ISshConnection connection = await ConnectAsync(clients, server.Port, signer);

		int code = await server.InterruptAsync();

		Assert.Equal(0, code);
		await connection.Closed.WaitAsync(Token);

		// Closed never fails; a later call says why the connection ended.
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => connection.OpenChannelAsync("session", cancellationToken: Token).AsTask());
		Assert.Equal(SshDisconnectReason.ByApplication, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-CLI-024")]
	public async Task PortInUse_FailsAndNamesTheAddress()
	{
		using TcpListener holder = new(IPAddress.Loopback, 0);
		holder.Start();
		int port = ((IPEndPoint)holder.LocalEndpoint).Port;
		await File.WriteAllTextAsync(_folder["server.json"], Configuration(port: port), Token);
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, "serve", "--config", _folder["server.json"]);

		Assert.Equal(1, code);
		Assert.Contains($"127.0.0.1:{port}", terminal.Errors, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(".", "server.json")]
	[InlineData("keys", "host_key")]
	[InlineData("stores", "alice.keys")]
	[InlineData("link", "host_key")]
	[Trait("Case", "TC-CLI-027")]
	public async Task SftpRootHoldingAServerFile_StopsTheStart(string root, string held)
	{
		Directory.CreateDirectory(_folder["keys"]);
		Directory.CreateDirectory(_folder["stores"]);
		string hostKey = root is "keys" or "link" ? "keys/host_key" : "host_key";
		string store = root == "stores" ? "stores/alice.keys" : "alice.keys";
		File.Copy(_folder["host_key"], _folder["keys/host_key"]);
		File.Copy(_folder["alice.keys"], _folder["stores/alice.keys"]);

		if (root == "link")
		{
			try
			{
				_ = Directory.CreateSymbolicLink(_folder["link"], _folder["keys"]);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				Assert.Skip("This environment does not permit creating symbolic links.");
			}
		}

		await File.WriteAllTextAsync(
			_folder["server.json"],
			$$"""{ "port": 0, "hostKeys": ["{{hostKey}}"], "users": [ { "name": "alice", "authorizedKeys": "{{store}}", "sftpRoot": "{{root}}" } ] }""",
			Token);
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, "serve", "--config", _folder["server.json"]);

		Assert.Equal(2, code);
		Assert.Contains("sftpRoot", terminal.Errors, StringComparison.Ordinal);
		Assert.Contains(held, terminal.Errors, StringComparison.Ordinal);
		Assert.DoesNotContain(LISTENING, terminal.Output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("\"shell\": true", true, false, true)]
	[InlineData("\"exec\": true", true, false, true)]
	[InlineData("\"exec\": true", true, true, false)]
	[InlineData("\"exec\": true", false, false, false)]
	[InlineData("\"forwarding\": true", true, false, false)]
	[Trait("Case", "TC-CLI-028")]
	public async Task PrivilegedServer_RunsProgramsOnlyWhenAllowedTo(string setting, bool privileged, bool allowed, bool refused)
	{
		await File.WriteAllTextAsync(
			_folder["server.json"],
			$$"""{ "hostKeys": ["host_key"], "allowPrivilegedShell": {{(allowed ? "true" : "false")}}, "users": [ { "name": "alice", "authorizedKeys": "alice.keys", {{setting}} } ] }""",
			Token);

		ServerConfiguration configuration = await ServerConfiguration.LoadAsync(_folder["server.json"], Token);

		Assert.Equal(refused, configuration.PrivilegeProblem(privileged)?.Contains("allowPrivilegedShell", StringComparison.Ordinal) == true);
	}

	[Theory]
	[InlineData("server.json")]
	[InlineData("host_key")]
	[Trait("Case", "TC-CLI-029")]
	public async Task FileThatOthersCanWrite_StopsTheStart(string name)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes to judge.");
		await File.WriteAllTextAsync(_folder["server.json"], Configuration(), Token);
#pragma warning disable CA1416 // Skipped on Windows above.
		File.SetUnixFileMode(_folder[name], UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite);
#pragma warning restore CA1416
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, "serve", "--config", _folder["server.json"]);

		Assert.Equal(2, code);
		Assert.Contains(name, terminal.Errors, StringComparison.Ordinal);
		Assert.Contains("written by", terminal.Errors, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(UnixFileMode.GroupRead)]
	[InlineData(UnixFileMode.OtherRead)]
	[Trait("Case", "TC-CLI-030")]
	public async Task HostKeyThatOthersCanRead_StopsTheStart(UnixFileMode right)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes to judge.");
		await File.WriteAllTextAsync(_folder["server.json"], Configuration(), Token);
#pragma warning disable CA1416 // Skipped on Windows above.
		File.SetUnixFileMode(_folder["host_key"], UnixFileMode.UserRead | UnixFileMode.UserWrite | right);
#pragma warning restore CA1416
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, "serve", "--config", _folder["server.json"]);

		Assert.Equal(2, code);
		Assert.Contains("host_key", terminal.Errors, StringComparison.Ordinal);
		Assert.Contains("read or written by", terminal.Errors, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CLI-021")]
	public async Task PathWithABackslash_IsNamedAsItIs()
	{
		Terminal terminal = new();

		int code = await terminal.RunAsync(Token, "serve", "--config", _folder["no\\such.json"]);

		Assert.Equal(2, code);
		Assert.Contains(_folder["no\\such.json"], terminal.Errors, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("INT")]
	[InlineData("TERM")]
	[Trait("Case", "TC-CLI-023")]
	public async Task StopSignal_EndsTheProcessCleanly(string signal)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "A test cannot send a signal to one process on Windows.");
		await File.WriteAllTextAsync(_folder["server.json"], Configuration(), Token);
		ProcessStartInfo start = new("dotnet") { RedirectStandardOutput = true };
		start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "GoldBull.Apps.Cli.Ssh.dll"));
		start.ArgumentList.Add("serve");
		start.ArgumentList.Add("--config");
		start.ArgumentList.Add(_folder["server.json"]);
		using Process server = Process.Start(start)!;

		try
		{
			Assert.StartsWith(LISTENING, await server.StandardOutput.ReadLineAsync(Token), StringComparison.Ordinal);
			using Process kill = Process.Start("/bin/kill", [$"-{signal}", server.Id.ToString(CultureInfo.InvariantCulture)]);
			await server.WaitForExitAsync(Token);

			Assert.Equal(0, server.ExitCode);
		}
		finally
		{
			server.Kill();
		}
	}

	[Fact]
	[Trait("Case", "TC-CLI-025")]
	public async Task EncryptedHostKey_IsAskedFor_AndItsPassphraseAppearsNowhere()
	{
		const string PASSPHRASE = "canary-passphrase-5150";
		Assert.Equal(0, await new Terminal(PASSPHRASE).RunAsync(Token, "keygen", "--out", _folder["sealed_key"]));
		await File.WriteAllTextAsync(_folder["server.json"], Configuration().Replace("host_key", "sealed_key", StringComparison.Ordinal), Token);
		Terminal wrong = new("canary-wrong-5151");

		int refused = await wrong.RunAsync(Token, "serve", "--config", _folder["server.json"], "--verbose");

		Assert.Equal(2, refused);
		using CancellationTokenSource interrupt = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Terminal terminal = new(PASSPHRASE);
		Task<int> running = terminal.RunAsync(interrupt.Token, "serve", "--config", _folder["server.json"], "--verbose");

		while (!terminal.Output.Contains(LISTENING, StringComparison.Ordinal) && !running.IsCompleted)
		{
			await Task.Delay(10, Token);
		}

		await interrupt.CancelAsync();
		Assert.Equal(0, await running);
		Assert.Single(terminal.Prompts);
		Assert.DoesNotContain("canary", wrong.Output + wrong.Errors + terminal.Output + terminal.Errors, StringComparison.Ordinal);
	}

	public void Dispose()
	{
		_folder.Dispose();
		_timeout.Dispose();
	}

	private static string Configuration(string? listen = "127.0.0.1", int port = 0, bool legacy = false, bool noAuthentication = false, bool allowed = false) => $$"""
		{
			{{(listen is null ? string.Empty : $"\"listen\": [\"{listen}\"],")}}
			"port": {{port}},
			"hostKeys": ["host_key"],
			"legacyAlgorithms": {{(legacy ? "true" : "false")}},
			"allowPrivilegedShell": {{(allowed ? "true" : "false")}},
			"users": [
				{ "name": "alice", "authorizedKeys": "alice.keys", "noAuthentication": {{(noAuthentication ? "true" : "false")}}{{(allowed ? ", \"sftpRoot\": \"files\", \"forwarding\": true, \"exec\": true" : string.Empty)}} }
			]
		}
		""";

	private string HostFingerprint()
	{
		using ECDsa key = ECDsa.Create();
		key.ImportFromPem(File.ReadAllText(_folder["host_key"]));

		return TestKeys.Fingerprint(TestKeys.Blob(key));
	}

	private async Task<bool> ListenAsync(ISshConnection connection, string address)
	{
		byte[] data = new PeerDataWriter().WriteString(address).WriteUInt32(0).ToArray();
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest("tcpip-forward", data, WantReply: true), Token);

		return reply.Succeeded;
	}

	/// <summary>Writes an authorized keys store that holds one key of alice.</summary>
	private static void WriteKeyStore(string path, byte[] blob)
	{
		File.WriteAllText(path, $$"""
			{"format":"goldbull.authorized-keys","version":1}
			{"user":"alice","key":"{{Convert.ToBase64String(blob)}}"}
			""");

		// The store refuses a file that others can write.
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
	}

	private static ServiceProvider ClientServices()
	{
		ServiceCollection services = new();
		services.AddSshClient();

		return services.BuildServiceProvider();
	}

	private Task<ISshConnection> ConnectAsync(ServiceProvider clients, int port, ISshSigner signer) =>
		clients.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "127.0.0.1",
				Port = port,
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(signer)] },
			},
			Token).AsTask();

	/// <summary>Has one request refused through the session client, and the same request answered with CHANNEL_FAILURE.</summary>
	private async Task AssertRefusedAsync(ISshConnection connection, Func<ISshChannel, Task> start, string request, ReadOnlyMemory<byte> data)
	{
		await using ISshChannel first = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshChannel second = await connection.OpenChannelAsync("session", cancellationToken: Token);

		Exception? refused = await Record.ExceptionAsync(() => start(first));

		Assert.IsType<SshException>(refused);

		// A channel request returns false on SSH_MSG_CHANNEL_FAILURE only; a channel that closes instead throws.
		Assert.False(await second.SendRequestAsync(new SshRequest(request, data, WantReply: true), Token));
		Assert.False(connection.Closed.IsCompleted);
	}

	private async Task<Server> StartAsync(string configuration, params string[] options)
	{
		await File.WriteAllTextAsync(_folder["server.json"], configuration, Token);
		Server server = new(Token);
		await server.StartAsync(["serve", "--config", _folder["server.json"], .. options], Token);

		return server;
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}

	/// <summary>A run of <c>serve</c> that goes on until it is interrupted.</summary>
	private sealed class Server : IAsyncDisposable
	{
		private readonly CancellationTokenSource _interrupt;
		private Task<int> _running = Task.FromResult(0);

		public Server(CancellationToken cancellationToken) => _interrupt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		public Terminal Terminal { get; } = new();

		public List<IPEndPoint> Addresses { get; } = [];

		public int Port => Addresses[0].Port;

		/// <summary>Starts the tool and waits until it says where it listens.</summary>
		public async Task StartAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
		{
			_running = Terminal.RunAsync(_interrupt.Token, arguments);

			while (!Terminal.Output.Contains(LISTENING, StringComparison.Ordinal))
			{
				if (_running.IsCompleted)
				{
					Assert.Fail($"The server ended with {await _running}: {Terminal.Errors}");
				}

				await Task.Delay(10, cancellationToken);
			}

			// The lines are written one after the other, so a moment later all are there.
			await Task.Delay(100, cancellationToken);
			Addresses.AddRange(Terminal.Output.Split('\n', StringSplitOptions.TrimEntries)
				.Where(static line => line.StartsWith(LISTENING, StringComparison.Ordinal))
				.Select(static line => IPEndPoint.Parse(line[LISTENING.Length..])));
		}

		public async Task<int> InterruptAsync()
		{
			await _interrupt.CancelAsync();

			return await _running;
		}

		public async ValueTask DisposeAsync()
		{
			await _interrupt.CancelAsync();
			await ((Task)_running).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			_interrupt.Dispose();
		}
	}
}
