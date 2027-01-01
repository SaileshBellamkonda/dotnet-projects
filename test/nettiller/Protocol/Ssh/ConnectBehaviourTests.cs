// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What a connect shows to the caller, whatever library carries it: the order of the login methods, a key from a file, the connection details, the text encoding and the failures of a peer
/// that does not behave.
/// </summary>
public sealed class ConnectBehaviourTests
{
	private const string PEER_TEXT = "peer-says-password-is-hunter2";

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ClientKeyMaterial Key { get; } = ClientKeyMaterial.Create();

	/// <summary>An authorized key logs in and the password is never sent.</summary>
	[Fact]
	public async Task AuthorizedKey_IsUsedBeforeThePassword_WhichIsNeverSent()
	{
		CarrierServerOptions options = new();
		options.AuthorizedKeys[CarrierServerOptions.DEFAULT_USER] = [Key.PublicBlob];
		await using CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: Ct);

		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server))
			.CreateAsync(SshScenarioEndpoint.For(server).Request(privateKey: Key.PrivateKey), Ct);

		// The server is asked about a key and then given the signature, so one login can be recorded twice.
		Assert.NotEmpty(server.Logins);
		Assert.All(server.AuthAttempts, static attempt => Assert.DoesNotContain("password:", attempt, StringComparison.Ordinal));
	}

	/// <summary>A key the server refuses is followed by the password.</summary>
	[Fact]
	public async Task RefusedKey_FallsBackToThePassword()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server))
			.CreateAsync(SshScenarioEndpoint.For(server).Request(privateKey: Key.PrivateKey), Ct);

		List<string> attempts = [.. server.AuthAttempts.Where(static attempt => !attempt.StartsWith("none:", StringComparison.Ordinal))];
		Assert.StartsWith("publickey:", attempts[0], StringComparison.Ordinal);
		Assert.Equal($"password:{CarrierServerOptions.DEFAULT_USER}:True", attempts[^1]);
	}

	/// <summary>A private key read from a file logs in.</summary>
	[Fact]
	public async Task PrivateKeyFile_LogsIn()
	{
		CarrierServerOptions options = new();
		options.AuthorizedKeys[CarrierServerOptions.DEFAULT_USER] = [Key.PublicBlob];
		await using CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: Ct);
		DirectoryInfo directory = Directory.CreateTempSubdirectory("nt-ssh-key-");
		try
		{
			string path = Path.Combine(directory.FullName, "id");
			await File.WriteAllTextAsync(path, Key.PrivateKey, Ct);
			DeviceTransportRequest request = SshHarness.Request(CarrierServer.HOST, server.Port, password: null, privateKeyPath: path);

			await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(request, Ct);

			await AuthenticationScenarios.AssertShellAnswersAsync(transport, Ct);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	/// <summary>A missing key file fails authentication before any socket is opened.</summary>
	[Fact]
	public async Task MissingPrivateKeyFile_IsAnAuthenticationFailure_BeforeASocketIsOpened()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		string missing = Path.Combine(Path.GetTempPath(), "nt-" + Guid.NewGuid().ToString("N"));
		DeviceTransportRequest request = SshHarness.Request(CarrierServer.HOST, server.Port, privateKeyPath: missing);

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(request, Ct));

		Assert.False(failure.IsDeviceRefusal);
		Assert.Equal(0, server.AcceptedConnections);
	}

	/// <summary>The connection details report the server version and the host key, with and without a shell.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ConnectionDetails_ReportTheServerVersionAndTheHostKey(bool openShell)
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		DeviceTransportRequest request = SshHarness.Request(CarrierServer.HOST, server.Port, openShell: openShell);

		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(request, Ct);

		DeviceConnectionDetails details = Assert.IsAssignableFrom<IDeviceConnectionDetailsSource>(transport).ConnectionDetails;
		Assert.Equal(InProcessSshHost.Identification, details.ServerVersion);
		Assert.Equal(HostKeyMaterial.Algorithm, details.HostKeyName);
		Assert.Equal(server.FingerprintSha256, details.HostKeyFingerprintSha256);
	}

	/// <summary>A refused host key is reported with its key type.</summary>
	[Fact]
	public async Task RefusedHostKey_NamesTheKeyType()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshOptions options = SshHarness.Pinned(CarrierServer.HOST, server.Port, HostKeyMaterial.Create().FingerprintSha256);

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(server), Ct));

		Assert.Equal(HostKeyMaterial.Algorithm, failure.HostKeyName);
		Assert.Empty(server.AuthAttempts);
	}

	/// <summary>Shell text is sent in the encoding the request names.</summary>
	[Fact]
	public async Task ShellText_IsSentInTheEncodingOfTheRequest()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { RawShell = true }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct, encoding: Encoding.Latin1);
		Assert.True(await StreamReading.PollAsync(() => server.Shell is not null, _bound, Ct), "The server saw no shell.");

		await transport.WriteAsync("\u00e9\n", Ct);

		Assert.True(await StreamReading.PollAsync(() => server.Shell!.ReceivedBytes().Length >= 2, _bound, Ct), "The text did not arrive.");
		Assert.Equal([0xE9, (byte)'\n'], server.Shell!.ReceivedBytes());
	}

	/// <summary>A peer that is not an SSH server is a connection failure that does not repeat its text.</summary>
	[Theory]
	[InlineData("")]
	[InlineData("HTTP/1.1 400 " + PEER_TEXT + "\r\n\r\n")]
	public async Task PeerThatIsNotAnSshServer_IsAConnectionFailure_WithoutItsText(string greeting)
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny };
		Task<IDeviceTransport> connect = SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, port), Ct).AsTask();

		// The peer stays open until the connect has failed, so that closing it cannot reset the connection before the greeting was read.
		using TcpClient peer = await listener.AcceptTcpClientAsync(Ct);
		await peer.GetStream().WriteAsync(Encoding.ASCII.GetBytes(greeting), Ct);
		peer.Client.Shutdown(SocketShutdown.Send);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => connect.WaitAsync(_bound, Ct));

		Assert.Contains($"'{CarrierServer.HOST}:{port}'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
	}
}
