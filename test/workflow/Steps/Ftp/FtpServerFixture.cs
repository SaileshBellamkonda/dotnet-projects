// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using DotNet.Testcontainers.Configurations;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Starts one real FTP server in a container, with TLS under a certificate that no client trusts.</summary>
/// <remarks>
/// Without a Docker engine nothing starts and every test that asks for the server skips; with one, a failure to start fails the tests. A server
/// names the port of a data connection itself, so those ports are published under the same numbers, from a block that was free at the start.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public abstract class FtpServerFixture : IAsyncLifetime
{
	private const int CONTROL_PORT = 21;
	private const int DATA_PORTS = 10;

	/// <summary>The account of the server, whose home folder is <c>/data</c> and is all that it sees.</summary>
	internal const string USER = "alice";

	private IContainer? _container;
	private string? _skipReason;

	private protected FtpServerFixture()
	{
		using RSA key = RSA.Create(2048);
		CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
		CertificatePem = certificate.ExportCertificatePem() + "\n";
		KeyPem = key.ExportPkcs8PrivateKeyPem() + "\n";
		Thumbprint = certificate.GetCertHashString(HashAlgorithmName.SHA256);
	}

	/// <summary>Gets the password of <see cref="USER"/>, made for this run.</summary>
	internal string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

	/// <summary>Gets the SHA-256 thumbprint of the certificate of the server.</summary>
	internal string Thumbprint { get; }

	/// <summary>Gets the published port of the control connection.</summary>
	internal int Port => Running.GetMappedPublicPort(CONTROL_PORT);

	/// <summary>Gets the value of the <c>Tls</c> setting that the server calls for.</summary>
	internal abstract string Tls { get; }

	private protected string CertificatePem { get; }

	private protected string KeyPem { get; }

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		int first = FreePorts();
		ContainerBuilder builder = await ServerAsync(first, first + DATA_PORTS - 1, limit.Token).ConfigureAwait(false);
		builder = builder
			.WithPortBinding(CONTROL_PORT, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(
				new Greets(Tls == "Implicit", Thumbprint), static strategy => strategy.WithTimeout(TimeSpan.FromMinutes(1))));
		foreach (int port in Enumerable.Range(first, DATA_PORTS))
		{
			builder = builder.WithPortBinding(port, port);
		}

		_container = builder.Build();
		await _container.StartAsync(limit.Token).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		GC.SuppressFinalize(this);
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Builds the steps over a connection that reaches the server and accepts its certificate by the thumbprint, with
	/// <paramref name="changes"/> applied to it, or skips the calling test when no Docker engine answers.
	/// </summary>
	internal ServiceProvider Services(Action<FtpStepOptions>? options = null, params (string Key, string? Value)[] changes)
		=> FtpStepsHost.Services(server: null, options, FtpStepsHost.Connection(
		[
			("Host", Host),
			("Port", Port.ToString(CultureInfo.InvariantCulture)),
			("Tls", Tls),
			("Auth:Password", Password),
			("CertificateThumbprint", Thumbprint),
			.. changes,
		]));

	/// <summary>Gets the name under which the server is reached; a name, since .NET resumes no TLS session with an IP address.</summary>
	internal string Host => IPAddress.TryParse(Running.Hostname, out IPAddress? address) && IPAddress.IsLoopback(address) ? "localhost" : Running.Hostname;

	/// <summary>Runs a shell script in the home folder of the account and hands what it made to the account.</summary>
	internal async Task<string> RunAsync(string script, CancellationToken cancellationToken)
	{
		ExecResult result = await Running
			.ExecAsync(["sh", "-c", $"set -e; cd /data; {script.ReplaceLineEndings("\n")}\nchown -R {USER} /data"], cancellationToken)
			.ConfigureAwait(false);
		Assert.True(result.ExitCode == 0, result.Stderr);
		return result.Stdout.Trim();
	}

	/// <summary>Describes the container of the server, whose data connections use the ports from <paramref name="first"/> to <paramref name="last"/>.</summary>
	private protected abstract Task<ContainerBuilder> ServerAsync(int first, int last, CancellationToken cancellationToken);

	private IContainer Running
	{
		get
		{
			if (_skipReason is not null)
			{
				Assert.Skip(_skipReason);
			}

			return _container!;
		}
	}

	// A block of ports that nothing listens on, below the ports that outgoing connections get, picked at random so that two runs side by side
	// rarely meet. They are not bound to find out: Rancher Desktop does not forward a port that a process of the host held a moment before
	private static int FreePorts()
	{
		HashSet<int> taken = [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(static listener => listener.Port)];
		for (int attempt = 0; attempt < 100; attempt++)
		{
			int first = RandomNumberGenerator.GetInt32(20_000, 32_000);
			if (!Enumerable.Range(first, DATA_PORTS).Any(taken.Contains))
			{
				return first;
			}
		}

		throw new InvalidOperationException("No block of free ports was found.");
	}

	// The published port can be open before the server behind it greets
	private sealed class Greets(bool implicitTls, string thumbprint) : IWaitUntil
	{
		public async Task<bool> UntilAsync(IContainer container)
		{
			using CancellationTokenSource limit = new(TimeSpan.FromSeconds(5));
			try
			{
				using TcpClient client = new();
				await client.ConnectAsync(container.Hostname, container.GetMappedPublicPort(CONTROL_PORT), limit.Token).ConfigureAwait(false);
				Stream stream = client.GetStream();
				if (implicitTls)
				{
					SslStream secured = new(
						stream,
						leaveInnerStreamOpen: false,
						(_, certificate, _, _) => certificate?.GetCertHashString(HashAlgorithmName.SHA256) == thumbprint);
					stream = secured;
					await secured.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = "localhost" }, limit.Token).ConfigureAwait(false);
				}

				using StreamReader reader = new(stream, Encoding.ASCII);
				return await reader.ReadLineAsync(limit.Token).ConfigureAwait(false) is { } line && line.StartsWith("220", StringComparison.Ordinal);
			}
			catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException or OperationCanceledException)
			{
				return false;
			}
		}
	}
}
