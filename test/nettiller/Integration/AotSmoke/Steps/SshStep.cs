// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The SSH package without a real SSH server: the options configured in code, private keys (RSA, ECDSA and an encrypted PKCS#8 one) parsed from text and a key in the OpenSSH format refused (both before
/// any connection is made), and the start of the handshake against a listener that only prints a banner and closes. The carrier against a real sshd is not part of this host.
/// </summary>
internal static class SshStep
{
	private const string PASSPHRASE = "Sm0ke-Passphrase";

	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("ssh");

		int methods = 0;
		ServiceCollection services = new();
		_ = services
			.AddNetTiller(options =>
			{
				options.ConnectionTimeout = TimeSpan.FromSeconds(10);
				options.ReadTimeout = TimeSpan.FromSeconds(10);
				options.SessionCloseTimeout = TimeSpan.FromSeconds(2);
			})
			.ConfigureDrivers(static drivers => drivers.AddDefaultDrivers())
			.UseSshProtocol(ssh =>
			{
				ssh.AllowKeyboardInteractive = false;
				ssh.HostKeyFingerprints[ScriptedTelnetDevice.Host] = PinnedFingerprint();
				ssh.ConfigureConnectionIdentity = identity =>
				{
					methods = identity.Credentials?.Methods.Count ?? 0;
					return identity;
				};
			});
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		using RSA rsa = RSA.Create(2048);
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		PbeParameters protection = new(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, iterationCount: 10_000);
		(string Name, string Pem, string? Passphrase)[] keys =
		[
			("rsa", rsa.ExportRSAPrivateKeyPem(), null),
			("ecdsa", ecdsa.ExportECPrivateKeyPem(), null),
			("encrypted pkcs8", ecdsa.ExportEncryptedPkcs8PrivateKeyPem(PASSPHRASE, protection), PASSPHRASE),
		];

		foreach ((string name, string pem, string? passphrase) in keys)
		{
			methods = 0;
			using BannerListener listener = new("SSH-2.0-SmokeServer\r\n");
			DeviceProbeResult probe = await client.TestConnectionAsync(
				new DeviceTarget(ScriptedTelnetDevice.Host, listener.Port, "linux", Credentials: new DeviceCredentials("admin", PrivateKey: pem, PrivateKeyPassphrase: passphrase)),
				cancellationToken);
			SmokeOutput.Fact(name + " key, handshake stopped by the server: connected", SmokeOutput.YesNo(probe.Connected));
			SmokeOutput.Fact(name + " key, error kind", probe.ErrorKind ?? "(none)");
			SmokeOutput.Check(name + " private key was parsed and the connection was prepared", methods > 0);
			SmokeOutput.Check(name + " key does not appear in the result", !(probe.Error ?? string.Empty).Contains("PRIVATE KEY", StringComparison.Ordinal));
		}

		DeviceProbeResult openSshKey = await client.TestConnectionAsync(
			new DeviceTarget(ScriptedTelnetDevice.Host, 22, "linux", Credentials: new DeviceCredentials("admin", PrivateKey: "-----BEGIN OPENSSH PRIVATE KEY-----\nb3BlbnNzaA==\n-----END OPENSSH PRIVATE KEY-----\n")),
			cancellationToken);
		SmokeOutput.Fact("openssh format key: error kind", openSshKey.ErrorKind ?? "(none)");
		SmokeOutput.Fact("openssh format key: error", openSshKey.Error ?? "(none)");

		using (BannerListener listener = new("this is not an ssh server\r\n"))
		{
			DeviceProbeResult notSsh = await client.TestConnectionAsync(
				new DeviceTarget(ScriptedTelnetDevice.Host, listener.Port, "linux", Credentials: new DeviceCredentials("admin", "Sm0ke-Pa55")),
				cancellationToken);
			SmokeOutput.Fact("not an ssh server: connected", SmokeOutput.YesNo(notSsh.Connected));
			SmokeOutput.Fact("not an ssh server: error kind", notSsh.ErrorKind ?? "(none)");
		}

		DeviceProbeResult badKey = await client.TestConnectionAsync(
			new DeviceTarget(ScriptedTelnetDevice.Host, 22, "linux", Credentials: new DeviceCredentials("admin", PrivateKey: "-----BEGIN RSA PRIVATE KEY-----\nnot a key\n-----END RSA PRIVATE KEY-----\n")),
			cancellationToken);
		SmokeOutput.Fact("unreadable key: connected", SmokeOutput.YesNo(badKey.Connected));
		SmokeOutput.Fact("unreadable key: error kind", badKey.ErrorKind ?? "(none)");
		SmokeOutput.Fact("unreadable key: error", badKey.Error ?? "(none)");
	}

	private static string PinnedFingerprint() => "SHA256:" + Convert.ToBase64String(SHA256.HashData("nettiller-aot-smoke"u8)).TrimEnd('=');

	/// <summary>
	/// A listener on the loopback interface that prints one text to every client and closes the connection.
	/// </summary>
	private sealed class BannerListener : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		private readonly CancellationTokenSource _stop = new();

		private readonly Task _accepting;

		private readonly byte[] _banner;

		internal BannerListener(string banner)
		{
			_banner = Encoding.ASCII.GetBytes(banner);
			_listener.Start();
			Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
			_accepting = Task.Run(AcceptAsync, CancellationToken.None);
		}

		internal int Port { get; }

		public void Dispose()
		{
			_stop.Cancel();
			_listener.Stop();
			_listener.Dispose();
			_ = _accepting.Wait(TimeSpan.FromSeconds(5));
			_stop.Dispose();
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A background listener of the host: a failed accept ends it, a failed write ends one connection.")]
		private async Task AcceptAsync()
		{
			while (!_stop.IsCancellationRequested)
			{
				try
				{
					using TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
					await client.GetStream().WriteAsync(_banner, _stop.Token);
				}
				catch (Exception)
				{
					return;
				}
			}
		}
	}
}
