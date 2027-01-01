// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Interop.Peers;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Interop.OpenSsh;

/// <summary>
/// One OpenSSH server in a container, shared by the tests of <see cref="OpenSshServerCollection"/>. The same container
/// holds the OpenSSH client that connects to the servers of these tests.
/// </summary>
/// <remarks>
/// <para>
/// The container is started once for the collection, and only when a Docker engine answers. When none does, nothing is
/// started and every test that asks for the server skips with the reason. When an engine answers and the server cannot be
/// started or does not answer on its published port, the failure propagates and the tests of the collection fail.
/// </para>
/// <para>
/// The server is a peer for black-box tests. What it does changes nothing without a clause of a specification.
/// </para>
/// <para>
/// Every key and the password are made for one run. The configuration turns on the older algorithms of the libraries, so
/// that each can be tried, and turns off the penalties OpenSSH puts on an address that fails to log in, because the tests
/// fail to log in on purpose.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Test fixture consumed via xUnit's ICollectionFixture, which requires a public type.")]
public sealed class OpenSshServerFixture : IAsyncLifetime
{
	/// <summary>The user the server lets in with <see cref="UserKey"/> and <see cref="Password"/>.</summary>
	internal const string USER_NAME = "interop";

	/// <summary>The port that lets the user in with one method.</summary>
	internal const ushort SERVER_PORT = 2222;

	/// <summary>The port whose server process asks for new keys after every mebibyte.</summary>
	internal const ushort REKEY_PORT = 2223;

	/// <summary>The port that wants a public key and then the password.</summary>
	internal const ushort TWO_METHOD_PORT = 2224;

	/// <summary>The host this process says it is when it logs in with the host-based method.</summary>
	internal const string CLIENT_HOST_NAME = "client.interop.test";

	// OpenSSH 10.3p1 as LinuxServer.io packages it (the image files are GPL-3.0-only, OpenSSH has a BSD-style licence),
	// pinned by the digest of the index of its platforms. The image is run, never redistributed.
	private const string IMAGE = "lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237@sha256:946fa26105e0ec212fdf821b9ddc59aab65f2c2d07c02b25ff0f5001fc332ff0";

	// The image makes its host keys here when the container starts for the first time, so each run has its own.
	private const string HOST_KEYS = "/config/ssh_host_keys/";

	private const string CONFIGURATION_FILE = "/config/sshd/sshd_config";

	private const string REKEY_CONFIGURATION_FILE = "/config/sshd/rekey_config";

	private const string P384_KEY_FILE = "/config/sshd/host_ecdsa_p384";

	private const string P521_KEY_FILE = "/config/sshd/host_ecdsa_p521";

	// Listen addresses in place of a Port line, which the image would rewrite. The + adds to what the server offers.
	private const string CONFIGURATION = """
		ListenAddress 0.0.0.0:2222
		ListenAddress [::]:2222
		ListenAddress 0.0.0.0:2224
		HostKey /config/sshd/host_ecdsa_p384
		HostKey /config/sshd/host_ecdsa_p521
		AuthorizedKeysFile .ssh/authorized_keys
		PasswordAuthentication yes
		KbdInteractiveAuthentication yes
		UsePAM yes
		PidFile /config/sshd.pid
		Subsystem sftp internal-sftp
		PerSourcePenalties no
		MaxStartups 100
		MaxAuthTries 10
		HostbasedAuthentication yes
		HostbasedUsesNameFromPacketOnly yes
		IgnoreRhosts shosts-only
		IgnoreUserKnownHosts no
		KexAlgorithms +diffie-hellman-group14-sha256,diffie-hellman-group16-sha512,diffie-hellman-group18-sha512,diffie-hellman-group-exchange-sha256,diffie-hellman-group14-sha1,diffie-hellman-group-exchange-sha1,diffie-hellman-group1-sha1,curve25519-sha256@libssh.org
		Ciphers +aes128-cbc,aes192-cbc,aes256-cbc,3des-cbc
		MACs +hmac-sha1-96,hmac-md5,hmac-md5-96
		HostKeyAlgorithms +ssh-rsa
		PubkeyAcceptedAlgorithms +ssh-rsa
		Match LocalPort 2224
			AuthenticationMethods publickey,password

		""";

	// A second server process for the one port whose limit is low, because the limit would reach every test otherwise.
	private const string REKEY_CONFIGURATION = """
		ListenAddress 0.0.0.0:2223
		HostKey /config/ssh_host_keys/ssh_host_ecdsa_key
		AuthorizedKeysFile .ssh/authorized_keys
		PidFile /tmp/rekey.pid
		RekeyLimit 1M

		""";

	// Starts that process as the user of the image and waits until it listens.
	private const string START_REKEY_SERVER =
		"s6-setuidgid interop /usr/sbin/sshd.pam -f /config/sshd/rekey_config -E /tmp/rekey.log"
		+ " && for i in $(seq 50); do nc -z 127.0.0.1 2223 && exit 0; sleep 0.2; done; cat /tmp/rekey.log >&2; exit 1";

	// The first start pulls the image.
	private static readonly TimeSpan _startTimeout = TimeSpan.FromMinutes(5);

	private static readonly TimeSpan _answerTimeout = TimeSpan.FromMinutes(1);

	private readonly ISshPrivateKey _clientHostKey = SshEcdsaKeyType.NistP256.Generate();

	private readonly Dictionary<string, ISshPrivateKey> _userKeys = new(StringComparer.Ordinal);

	private readonly List<SshPublicKey> _hostKeys = [];

	private IContainer? _container;

	private string? _skipReason;

	/// <summary>Gets the password of <see cref="USER_NAME"/>.</summary>
	internal string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

	/// <summary>Gets the ECDSA key of <see cref="USER_NAME"/> on the curve nistp256.</summary>
	internal ISshPrivateKey UserKey => UserKeyOf(SshEcdsaKeyType.NistP256.Name);

	/// <summary>Gets the key of the host <see cref="CLIENT_HOST_NAME"/>, which the server trusts for <see cref="USER_NAME"/>.</summary>
	internal ISshSigner ClientHostKey => _clientHostKey;

	/// <summary>Gets the keys the server proves itself with, or skips the calling test when no Docker engine answers.</summary>
	internal IReadOnlyList<SshPublicKey> HostKeys
	{
		get
		{
			_ = RequireContainer();

			return new ReadOnlyCollection<SshPublicKey>(_hostKeys);
		}
	}

	/// <summary>Gets the ECDSA key the server proves itself with, or skips the calling test when no Docker engine answers.</summary>
	/// <returns>The host key, read from inside the container.</returns>
	internal SshPublicKey RequireHostKey() => HostKeys[0];

	/// <summary>Gets the name the published ports are reached at.</summary>
	internal string HostName => RequireContainer().Hostname;

	/// <summary>Gets the container, or skips the calling test when no Docker engine answers.</summary>
	/// <returns>The running container.</returns>
	public IContainer RequireContainer()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return _container!;
	}

	/// <summary>Gets the key of <see cref="USER_NAME"/> with a key type.</summary>
	/// <param name="keyType">The name of the key type.</param>
	/// <returns>The key, which the server lets in.</returns>
	internal ISshPrivateKey UserKeyOf(string keyType)
	{
		_ = RequireContainer();

		return _userKeys[keyType];
	}

	/// <summary>Gets the published port of a port of the container.</summary>
	/// <param name="containerPort">The port inside.</param>
	/// <returns>The port on this machine.</returns>
	internal int PublishedPort(ushort containerPort) => RequireContainer().GetMappedPublicPort(containerPort);

	/// <summary>Runs a shell script in the container.</summary>
	/// <param name="script">The script.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <returns>The output and the exit status.</returns>
	internal Task<ExecResult> RunAsync(string script, CancellationToken cancellationToken) =>
		RequireContainer().ExecAsync(["sh", "-c", script], cancellationToken);

	/// <summary>Lets one more public key in as <see cref="USER_NAME"/>.</summary>
	/// <param name="key">The key.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <returns>A task that completes when the key is added.</returns>
	internal async Task AuthorizeAsync(SshPublicKey key, CancellationToken cancellationToken)
	{
		ExecResult added = await RunAsync($"echo '{Line(key)}' >> /config/.ssh/authorized_keys", cancellationToken);
		Assert.True(added.ExitCode == 0, added.Stderr);
	}

	/// <summary>Finds the name under which the container reaches a port that this process listens on.</summary>
	/// <param name="port">The port listened on.</param>
	/// <param name="cancellationToken">A token that cancels the search.</param>
	/// <returns>The name or address of this machine, as seen from the container.</returns>
	/// <remarks>Docker Desktop and Rancher Desktop give the host a name; a plain engine is reached at the gateway of the container.</remarks>
	internal async Task<string> FindThisMachineAsync(int port, CancellationToken cancellationToken)
	{
		if (OperatingSystem.IsWindows())
		{
			await BerthSettings.ExposeHostPortsAsync(checked((ushort)port), cancellationToken);
		}

		ExecResult found = await RunAsync(
			$$"""
			for h in host.gb-berth.internal host.docker.internal "$(ip route | awk '/^default/ {print $3}')"; do
				nc -z -w 3 "$h" {{port}} 2>/dev/null && echo "$h" && exit 0
			done
			exit 1
			""".ReplaceLineEndings("\n"),
			cancellationToken);
		Assert.True(found.ExitCode == 0, "The container reaches no port of this machine.");

		return found.Stdout.Trim();
	}

	/// <summary>Reads the identification line the server sends on its published port.</summary>
	/// <param name="cancellationToken">A token that cancels the read.</param>
	/// <returns>The line, without its line end.</returns>
	public Task<string> ReadIdentificationAsync(CancellationToken cancellationToken) => ReadIdentificationAsync(RequireContainer(), cancellationToken);

	/// <inheritdoc />
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync();

		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";

			return;
		}

		using CancellationTokenSource limit = new(_startTimeout);
		MakeUserKeys();
		using ISshPrivateKey p384 = SshEcdsaKeyType.NistP384.Generate();
		using ISshPrivateKey p521 = SshEcdsaKeyType.NistP521.Generate();
		// A container cannot connect to Windows from a WSL engine, so Berth carries its connections there. The forwarder has
		// to run before the container is built, which then gets its name.
		if (OperatingSystem.IsWindows())
		{
			await BerthSettings.ExposeHostPortsAsync([], limit.Token);
		}

		ContainerBuilder builder = new ContainerBuilder(IMAGE)
			.WithEnvironment("USER_NAME", USER_NAME)
			.WithEnvironment("PUBLIC_KEY", string.Join('\n', _userKeys.Values.Select(static key => Line(key.PublicKey))))
			.WithEnvironment("PASSWORD_ACCESS", "true")
			.WithEnvironment("USER_PASSWORD", Password)
			.WithResourceMapping(Encoding.ASCII.GetBytes(CONFIGURATION.ReplaceLineEndings("\n")), FilePath.Of(CONFIGURATION_FILE))
			.WithResourceMapping(Encoding.ASCII.GetBytes(REKEY_CONFIGURATION.ReplaceLineEndings("\n")), FilePath.Of(REKEY_CONFIGURATION_FILE))
			.WithResourceMapping(Pem(p384), FilePath.Of(P384_KEY_FILE))
			.WithResourceMapping(Pem(p521), FilePath.Of(P521_KEY_FILE))
			.WithPortBinding(SERVER_PORT, assignRandomHostPort: true)
			.WithPortBinding(REKEY_PORT, assignRandomHostPort: true)
			.WithPortBinding(TWO_METHOD_PORT, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new Answers(), static strategy => strategy.WithTimeout(_answerTimeout)));
		_container = builder.Build();
		await _container.StartAsync(limit.Token);
		ExecResult started = await _container.ExecAsync(["sh", "-c", START_REKEY_SERVER], limit.Token);

		if (started.ExitCode != 0)
		{
			throw new InvalidOperationException("The server with the low rekey limit did not start: " + started.Stderr);
		}

		// What host-based authentication trusts: the key of the client's host, and the user it may log in as (sshd(8)).
		ExecResult trusted = await _container.ExecAsync(
			[
				"sh",
				"-c",
				$"cd /config && echo '{CLIENT_HOST_NAME} {USER_NAME}' > .shosts && echo '{CLIENT_HOST_NAME} {Line(_clientHostKey.PublicKey)}' > .ssh/known_hosts"
					+ $" && chown {USER_NAME} .shosts .ssh/known_hosts && chmod 600 .shosts .ssh/known_hosts",
			],
			limit.Token);

		if (trusted.ExitCode != 0)
		{
			throw new InvalidOperationException("The host-based trust was not written: " + trusted.Stderr);
		}


		foreach (string file in (string[])["ssh_host_ecdsa_key.pub", "ssh_host_ed25519_key.pub", "ssh_host_rsa_key.pub"])
		{
			_hostKeys.Add(await ReadPublicKeyAsync(_container, HOST_KEYS + file, limit.Token));
		}

		_hostKeys.Add(p384.PublicKey);
		_hostKeys.Add(p521.PublicKey);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync();
		}

		foreach (ISshPrivateKey key in _userKeys.Values)
		{
			key.Dispose();
		}

		_clientHostKey.Dispose();
	}

	/// <summary>Writes a public key as one line of an authorized keys or known hosts file.</summary>
	/// <param name="key">The key.</param>
	/// <returns>The key type and the key blob in base64.</returns>
	internal static string Line(SshPublicKey key) => $"{key.KeyType} {Convert.ToBase64String(key.Blob.Span)}";

	// PKCS#8 in the textual form of RFC 7468 section 10.
	private static byte[] Pem(ISshPrivateKey key) =>
		Encoding.ASCII.GetBytes(PemEncoding.WriteString("PRIVATE KEY", key.ExportPkcs8PrivateKey().Span).ReplaceLineEndings("\n") + "\n");

	private void MakeUserKeys()
	{
		ISshPrivateKey[] keys =
		[
			SshEcdsaKeyType.NistP256.Generate(),
			SshEcdsaKeyType.NistP384.Generate(),
			SshEcdsaKeyType.NistP521.Generate(),
			new SshRsaKeyType().Generate(3072),
			InteropAlgorithms.NewEd25519Key(),
		];

		foreach (ISshPrivateKey key in keys)
		{
			_userKeys.Add(key.PublicKey.KeyType, key);
		}
	}

	// The file holds one line: the key type, the key blob in base64, and a comment.
	private static async Task<SshPublicKey> ReadPublicKeyAsync(IContainer container, string path, CancellationToken cancellationToken)
	{
		string line = Encoding.ASCII.GetString(await container.ReadFileAsync(path, cancellationToken));
		string[] fields = line.Split(' ', 3, StringSplitOptions.TrimEntries);

		return new SshPublicKey { KeyType = fields[0], Blob = Convert.FromBase64String(fields[1]) };
	}

	private static async Task<string> ReadIdentificationAsync(IContainer container, CancellationToken cancellationToken)
	{
		using TcpClient client = new();
		await client.ConnectAsync(container.Hostname, container.GetMappedPublicPort(SERVER_PORT), cancellationToken);
		using StreamReader reader = new(client.GetStream(), Encoding.ASCII);

		// A server may send other lines before its identification (RFC 4253 section 4.2).
		while (await reader.ReadLineAsync(cancellationToken) is { } line)
		{
			if (line.StartsWith("SSH-", StringComparison.Ordinal))
			{
				return line;
			}
		}

		throw new IOException("The connection closed before an identification line came.");
	}

	// The port of a container can be open before the server behind it answers, and only the published port counts.
	private sealed class Answers : IWaitUntil
	{
		private static readonly TimeSpan _attempt = TimeSpan.FromSeconds(5);

		public async Task<bool> UntilAsync(IContainer container)
		{
			using CancellationTokenSource limit = new(_attempt);

			try
			{
				_ = await ReadIdentificationAsync(container, limit.Token);

				return true;
			}
			catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException)
			{
				return false;
			}
		}
	}
}
