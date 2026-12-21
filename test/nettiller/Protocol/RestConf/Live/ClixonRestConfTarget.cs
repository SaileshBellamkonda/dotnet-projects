// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.NetTiller.Protocol.RestConf.Live;

/// <summary>
/// The Clixon example server (<c>clixon/hello</c>) in a throwaway container. The image serves clear-text RESTCONF without authentication; before it starts, its startup datastore is replaced by one with a TLS
/// socket that authenticates the client by certificate, and the certificates of the run are copied in. They are made in memory for each run.
/// </summary>
/// <remarks>
/// The server gets two options that the example leaves off. Without <c>CLICON_NOALPN_DEFAULT</c> Clixon closes a TLS connection whose client offers no ALPN, and .NET offers none for HTTP/1.1, the default of the
/// client. Without <c>CLICON_STREAM_DISCOVERY_RFC8040</c> it does not serve <c>ietf-restconf-monitoring</c>, which RFC 8040 section 9 asks of a server, and answers the read of the capabilities with status 400.
/// </remarks>
public sealed class ClixonRestConfTarget : RestConfLiveTarget
{
	/// <summary>The image the tests were run against, by digest.</summary>
	internal const string DEFAULT_IMAGE = "clixon/hello@sha256:c9dd7d931191efa2e819fd2d20ec122cbfac086ebf02ca557345c5120cc3f386";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string IMAGE_VARIABLE = "NETTILLER_IT_CLIXON_IMAGE";

	private const int HTTPS_PORT = 443;

	// The name of the client certificate is the user name that Clixon authenticates.
	private const string USER = "netops";

	private const string STARTUP_DATASTORE = """
		<config>
			<restconf xmlns="http://clicon.org/restconf">
				<enable>true</enable>
				<auth-type>client-certificate</auth-type>
				<pretty>false</pretty>
				<debug>0</debug>
				<log-destination>file</log-destination>
				<server-cert-path>/certs/server.pem</server-cert-path>
				<server-key-path>/certs/server.key</server-key-path>
				<server-ca-cert-path>/certs/ca.pem</server-ca-cert-path>
				<socket>
					<namespace>default</namespace>
					<address>0.0.0.0</address>
					<port>443</port>
					<ssl>true</ssl>
				</socket>
			</restconf>
		</config>
		""";

	// A file of the extra configuration directory of the example.
	private const string SERVER_OPTIONS = """
		<clixon-config xmlns="http://clicon.org/config">
			<CLICON_NOALPN_DEFAULT>http/1.1</CLICON_NOALPN_DEFAULT>
			<CLICON_STREAM_DISCOVERY_RFC8040>true</CLICON_STREAM_DISCOVERY_RFC8040>
		</clixon-config>
		""";

	/// <inheritdoc/>
	internal override string Image => Environment.GetEnvironmentVariable(IMAGE_VARIABLE) is { Length: > 0 } configured ? configured : DEFAULT_IMAGE;

	/// <inheritdoc/>
	internal override string Instructions => $"Pull it with: docker pull {DEFAULT_IMAGE}. Set {IMAGE_VARIABLE} to use another image of the example.";

	// The example model has no leaf: its one node that can be created and deleted is the presence container hello/world.
	/// <inheritdoc/>
	internal override RestConfLiveModel Model { get; } = new(
		ModuleName: "clixon-hello",
		ReadPath: "clixon-restconf:restconf",
		ReadContains: "client-certificate",
		WritePath: "clixon-hello:hello/world",
		WriteBody: """{"clixon-hello:world":{}}""",
		WrittenContains: "clixon-hello:world",
		PatchPath: "clixon-hello:hello",
		PatchTarget: "/world");

	/// <inheritdoc/>
	internal override async Task<RestConfLiveNode> StartAsync(CancellationToken cancellationToken)
	{
		DateTimeOffset now = DateTimeOffset.UtcNow;
		using ECDsa authorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using X509Certificate2 authority = Authority(authorityKey, now);
		using ECDsa serverKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using X509Certificate2 server = Leaf("CN=localhost", serverKey, authority, "1.3.6.1.5.5.7.3.1", now);
		using ECDsa clientKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using X509Certificate2 client = Leaf($"CN={USER}", clientKey, authority, "1.3.6.1.5.5.7.3.2", now);

#pragma warning disable CA2000 // the container is disposed by the caller of the start, or here when the start fails
		IContainer container = new ContainerBuilder(Image)
			.WithImagePullPolicy(PullPolicy.Never)
			.WithPortBinding(HTTPS_PORT, assignRandomHostPort: true)
			.WithResourceMapping(Encoding.ASCII.GetBytes(server.ExportCertificatePem()), FilePath.Of("/certs/server.pem"))
			.WithResourceMapping(Encoding.ASCII.GetBytes(serverKey.ExportPkcs8PrivateKeyPem()), FilePath.Of("/certs/server.key"))
			.WithResourceMapping(Encoding.ASCII.GetBytes(authority.ExportCertificatePem()), FilePath.Of("/certs/ca.pem"))
			.WithResourceMapping(Encoding.UTF8.GetBytes(STARTUP_DATASTORE), FilePath.Of("/usr/local/var/hello/startup_db"))
			.WithResourceMapping(Encoding.UTF8.GetBytes(SERVER_OPTIONS), FilePath.Of("/usr/local/etc/clixon/hello/smoke.xml"))
			.WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(HTTPS_PORT))
			.Build();
#pragma warning restore CA2000
		try
		{
			await container.StartAsync(cancellationToken);
		}
		catch
		{
			await container.DisposeAsync();
			throw;
		}

		string keyPem = clientKey.ExportPkcs8PrivateKeyPem();
		DeviceTarget target = new(container.Hostname)
		{
			Port = container.GetMappedPublicPort(HTTPS_PORT),
			Credentials = new DeviceCredentials { Username = USER, ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = keyPem },
		};

		// The secrets of this run are the private keys: each base64 line of them, so that a part of a key would be found too.
		string[] secrets = [.. KeyLines(keyPem), .. KeyLines(serverKey.ExportPkcs8PrivateKeyPem())];
		return new RestConfLiveNode(target, PinOf(server), RootPath: null, RestConfAuthenticationMode.Certificate, secrets, container);
	}

	private static IEnumerable<string> KeyLines(string pem) =>
		pem.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(static line => !line.StartsWith('-'));

	private static X509Certificate2 Authority(ECDsa key, DateTimeOffset now)
	{
		CertificateRequest request = new("CN=restconf-smoke-authority", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
		return request.CreateSelfSigned(now.AddHours(-1), now.AddDays(2));
	}

	private static X509Certificate2 Leaf(string subject, ECDsa key, X509Certificate2 authority, string usage, DateTimeOffset now)
	{
		CertificateRequest request = new(subject, key, HashAlgorithmName.SHA256);
		SubjectAlternativeNameBuilder names = new();
		names.AddIpAddress(IPAddress.Loopback);
		names.AddDnsName("localhost");
		request.CertificateExtensions.Add(names.Build());
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
		return request.Create(authority, now.AddHours(-1), now.AddDays(1), RandomNumberGenerator.GetBytes(16));
	}
}
