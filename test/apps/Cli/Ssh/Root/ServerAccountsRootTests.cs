// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 sections 6.2, 6.5, 7.1 and 7.2.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

using GoldBull.Apps.Cli.Ssh.Doubles;
using GoldBull.Ssh.Keys;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.Cli.Ssh.Root;

/// <summary>A running <c>serve</c> with operating system accounts: what its rules let each account do.</summary>
/// <remarks>Specification: RFC 4254 sections 6.2, 6.5, 7.1 and 7.2.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerAccountsRootTests : IAsyncLifetime
{
	// A member of goldbull-forwarders, whose rule allows forwarding only.
	private const string FORWARDER = "goldbull-forwarder";

	// Named by a rule that allows a shell only.
	private const string SHELL = "goldbull-shell";

	private const string LISTENING = "listening on ";

	private const string PASSPHRASE = "a passphrase of the host key";

	private readonly TestFolder _folder = new();

	// A server with accounts takes its host key only from a way that root alone can change, which the folder above is not.
	private readonly string _keys = Path.Combine("/var/lib", "goldbull-cli-tests-" + Guid.NewGuid().ToString("N"));

	private string HostKey => Path.Combine(_keys, "host_key");
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private Process? _server;
	private ServiceProvider? _clients;
	private int _port;

	private CancellationToken Token => _timeout.Token;

	private static bool InContainer =>
		OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess && Directory.Exists("/home/" + FORWARDER);

	public async ValueTask InitializeAsync()
	{
		if (!InContainer)
		{
			return;
		}

		_timeout.CancelAfter(TimeSpan.FromSeconds(90));
		await WriteHostKeyAsync();
		byte[] key = TestKeys.Write(_folder["user_key"]);

		foreach (string user in (string[])[FORWARDER, SHELL])
		{
			await InstallAsync(user, key);
		}

		await File.WriteAllTextAsync(
			_folder["server.json"],
			$$"""
			{ "accounts": "operatingSystem", "port": 0, "hostKeys": ["{{HostKey}}"], "users": [
				{ "group": "goldbull-forwarders", "forwarding": true },
				{ "name": "{{SHELL}}", "shell": true }
			] }
			""",
			Token);
		await StartServerAsync();
		ServiceCollection services = new();
		_ = services.AddSshClient();
		_clients = services.BuildServiceProvider();
	}

	public async ValueTask DisposeAsync()
	{
		if (_server is not null)
		{
			_server.Kill(entireProcessTree: true);
			await _server.WaitForExitAsync(CancellationToken.None);
			_server.Dispose();
		}

		if (_clients is not null)
		{
			await _clients.DisposeAsync();
		}

		_folder.Dispose();

		if (Directory.Exists(_keys))
		{
			Directory.Delete(_keys, recursive: true);
		}

		_timeout.Dispose();
	}

	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-CLI-034")]
	public async Task Accounts_RuleWithForwarding_ConnectsAndListensAndRunsNothing()
	{
		Assert.SkipUnless(InContainer, "Needs root on Linux and the accounts of container-setup.sh.");
		await using ISshConnection connection = await ConnectAsync(FORWARDER);
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();

		// Local forwarding: the server connects.
		await using ISshChannel direct = await connection.OpenChannelAsync("direct-tcpip", Direct(target), Token);
		using TcpClient reached = await target.AcceptTcpClientAsync(Token);
		await CarriesAsync(direct.Stream, reached.GetStream());

		// Remote forwarding: the server listens.
		Assert.True((await ListenAsync(connection)).Succeeded);

		await AssertProhibitedAsync(connection, "shell", ReadOnlyMemory<byte>.Empty);
		await AssertProhibitedAsync(connection, "exec", new PeerDataWriter().WriteString("id").ToArray());
		await AssertProhibitedAsync(connection, "subsystem", new PeerDataWriter().WriteString("sftp").ToArray());
	}

	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-CLI-035")]
	public async Task Accounts_RuleWithoutForwarding_NeitherConnectsNorListens()
	{
		Assert.SkipUnless(InContainer, "Needs root on Linux and the accounts of container-setup.sh.");
		await using ISshConnection connection = await ConnectAsync(SHELL);
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync("direct-tcpip", Direct(target), Token).AsTask());
		SshRequestReply listened = await ListenAsync(connection);

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.False(listened.Succeeded);
		Assert.False(target.Pending());
		await AssertProhibitedAsync(connection, "exec", new PeerDataWriter().WriteString("id").ToArray());
		await AssertProhibitedAsync(connection, "subsystem", new PeerDataWriter().WriteString("sftp").ToArray());

		// What its rule does allow.
		await using ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: Token);
		Assert.True(await session.SendRequestAsync(new SshRequest("shell", ReadOnlyMemory<byte>.Empty, WantReply: true), Token));
	}

	// The start check looks at the file the command names, so its owner counts as much as its mode.
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-CLI-036")]
	public async Task Accounts_HostKeyOfAnotherOwner_DoesNotStart()
	{
		Assert.SkipUnless(InContainer, "Needs root on Linux and the accounts of container-setup.sh.");
		using (Process owner = Process.Start("chown", [SHELL, HostKey]))
		{
			await owner.WaitForExitAsync(Token);
			Assert.Equal(0, owner.ExitCode);
		}

		using Process refused = StartTool();
		Task<string> output = refused.StandardOutput.ReadToEndAsync(Token);
		Task<string> errors = refused.StandardError.ReadToEndAsync(Token);

		try
		{
			await refused.WaitForExitAsync(Token);
		}
		finally
		{
			refused.Kill(entireProcessTree: true);
		}

		Assert.Equal(2, refused.ExitCode);
		Assert.Contains($"'{HostKey}' is not protected", await errors, StringComparison.Ordinal);
		Assert.DoesNotContain(LISTENING, await output, StringComparison.Ordinal);
	}

	private static SshChannelOptions Direct(TcpListener target) => new()
	{
		Data = new PeerDataWriter()
			.WriteString("127.0.0.1").WriteUInt32((uint)((IPEndPoint)target.LocalEndpoint).Port)
			.WriteString("127.0.0.1").WriteUInt32(4000)
			.ToArray(),
	};

	private async Task<SshRequestReply> ListenAsync(ISshConnection connection) =>
		await connection.SendGlobalRequestAsync(
			new SshRequest("tcpip-forward", new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32(0).ToArray(), WantReply: true),
			Token);

	private async Task AssertProhibitedAsync(ISshConnection connection, string request, ReadOnlyMemory<byte> data)
	{
		await using ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await session.SendRequestAsync(new SshRequest(request, data, WantReply: true), Token), request);
	}

	private async Task CarriesAsync(Stream from, Stream to)
	{
		byte[] sent = "carried"u8.ToArray();
		byte[] received = new byte[sent.Length];
		await from.WriteAsync(sent, Token);
		await from.FlushAsync(Token);
		await to.ReadExactlyAsync(received, Token);
		Assert.Equal(sent, received);
	}

	private async Task<ISshConnection> ConnectAsync(string user)
	{
		using ECDsa key = ECDsa.Create();
		key.ImportFromPem(await File.ReadAllTextAsync(_folder["user_key"], Token));
		using SshEcdsaPrivateKey signer = new(key);

		return await _clients!.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "127.0.0.1",
				Port = _port,
				UserName = user,
				HostTrust = new SshHostTrust { Verifier = new Trusting() },
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(signer)] },
			},
			Token);
	}

	// The key file of authorized_keys text, as the account owns it.
	private async Task InstallAsync(string user, byte[] blob)
	{
		string folder = $"/home/{user}/.ssh";
		Directory.CreateDirectory(folder);
		await File.WriteAllTextAsync(folder + "/authorized_keys", $"ecdsa-sha2-nistp256 {Convert.ToBase64String(blob)}\n", Token);

		using Process owner = Process.Start("chown", ["-R", $"{user}:{user}", folder]);
		await owner.WaitForExitAsync(Token);
		Assert.Equal(0, owner.ExitCode);

		if (OperatingSystem.IsLinux())
		{
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			File.SetUnixFileMode(folder + "/authorized_keys", UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
	}

	// The server is the tool as a program of its own, which starts its processes from itself.
	private async Task StartServerAsync()
	{
		_server = StartTool();
		// Drained, so that a server that writes there cannot stall.
		_ = _server.StandardError.ReadToEndAsync(CancellationToken.None);

		while (await _server.StandardOutput.ReadLineAsync(Token) is { } line)
		{
			if (line.StartsWith(LISTENING + "127.0.0.1:", StringComparison.Ordinal))
			{
				_port = int.Parse(line[(line.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture);

				return;
			}
		}

		Assert.Fail("The server did not listen.");
	}

	// The passphrase goes to the input, where the tool asks for it when that is not a terminal.
	private Process StartTool()
	{
		ProcessStartInfo start = new(Path.Combine(AppContext.BaseDirectory, "probe-aot", "GoldBull.Apps.Cli.Ssh"), ["serve", "--config", _folder["server.json"]])
		{
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		Process tool = Process.Start(start)!;
		tool.StandardInput.WriteLine(PASSPHRASE);
		tool.StandardInput.Close();

		return tool;
	}

	// Encrypted, so that the start also shows that the passphrase reaches the read the server does itself.
	private async Task WriteHostKeyAsync()
	{
		if (!OperatingSystem.IsLinux())
		{
			return;
		}

		_ = Directory.CreateDirectory(_keys);
		File.SetUnixFileMode(_keys, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		await File.WriteAllTextAsync(
			HostKey,
			key.ExportEncryptedPkcs8PrivateKeyPem(PASSPHRASE, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000)),
			Token);
		File.SetUnixFileMode(HostKey, UnixFileMode.UserRead | UnixFileMode.UserWrite);
	}

	private sealed class Trusting : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
