// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Docker.DotNet;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Images;

using IContainer = GoldBull.Berth.Containers.IContainer;
using DockerImageNotFoundException = Docker.DotNet.DockerImageNotFoundException;

namespace GoldBull.NetTiller.Protocol.NetConf.Live;

/// <summary>A started server: how a client reaches and trusts it.</summary>
/// <param name="Target">The device target, with its credentials.</param>
/// <param name="ServerPin">The pin of the certificate that the server presents.</param>
/// <param name="Secrets">The texts that must appear in no audit event, transcript entry or log.</param>
/// <param name="Server">What is torn down when the class is done.</param>
internal sealed record NetConfLiveNode(DeviceTarget Target, string ServerPin, IReadOnlyList<string> Secrets, IAsyncDisposable Server);

/// <summary>
/// A Netopeer2 server in a throwaway container, started once for a test class. Without a Docker engine, or without the image in the local image store, every test of the class is skipped with the
/// instructions; an image that is present and does not come up fails every test of the class. No image is pulled. The certificates are made in memory for each run.
/// </summary>
/// <remarks>
/// The image holds the built server but no prepared datastore and no start command, so the container runs the setup script that the Netopeer2 read-me names for that case, installs a small module for the
/// write rows, merges a TLS listen configuration shaped like the <c>example_configuration/tls_*.xml</c> files of Netopeer2 2.2.35, and runs the server in the foreground.
/// </remarks>
public sealed class Netopeer2Target : IAsyncLifetime
{
	/// <summary>The image the tests are written for, by digest.</summary>
	internal const string DEFAULT_IMAGE = "sysrepo/netopeer2@sha256:efc408c392a2970f211227ba3a79fe157281e3d2914b8c4298095e6be4f4fe91";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string IMAGE_VARIABLE = "NETTILLER_IT_NETOPEER2_IMAGE";

	/// <summary>The namespace of the module that the write rows change.</summary>
	internal const string SMOKE_NAMESPACE = "urn:goldbull:nettiller:smoke";

	private const int NETCONF_TLS_PORT = 6513;

	// The recovery user of the access control of sysrepo, so that the write rows are not refused.
	private const string NETCONF_USER = "root";

	// Ours, so that the write rows depend on no module of the image: one container with one free-text leaf.
	private const string SMOKE_MODULE = """
		module nettiller-smoke {
			namespace "urn:goldbull:nettiller:smoke";
			prefix nts;
			container smoke {
				leaf description {
					type string;
				}
			}
		}
		""";

	// The scripts are found and not addressed by a fixed path, because the image documents none.
	private const string START_SCRIPT = """
		set -e
		export NP2_MODULE_PERMS=600
		export LN2_MODULE_DIR="$(dirname "$(find /usr/share -name 'ietf-netconf-server@*.yang' | head -n 1)")"
		export NP2_MODULE_DIR="$(dirname "$(find /usr/share -name 'netopeer-notifications@*.yang' | head -n 1)")"
		bash "$(find / -type f -name setup.sh -path '*netopeer2*/scripts/*' | head -n 1)"
		sysrepoctl -i /smoke/nettiller-smoke.yang
		sysrepocfg --edit=/smoke/keystore.xml -m ietf-keystore -d running -f xml
		sysrepocfg --edit=/smoke/truststore.xml -m ietf-truststore -d running -f xml
		sysrepocfg --edit=/smoke/server.xml -m ietf-netconf-server -d running -f xml
		exec netopeer2-server -d -v 2
		""";

	private static readonly TimeSpan _startDeadline = TimeSpan.FromMinutes(5);

	private readonly Lock _sync = new();

	private Task<NetConfLiveNode>? _node;

	/// <summary>Gets the image reference the server runs.</summary>
	/// <value>A reference of the local image store.</value>
	private static string Image => Environment.GetEnvironmentVariable(IMAGE_VARIABLE) is { Length: > 0 } configured ? configured : DEFAULT_IMAGE;

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<NetConfLiveNode>? node;
		lock (_sync)
		{
			node = _node;
			_node = null;
		}

		// A start that skipped or failed disposed what it had started.
		if (node is null)
		{
			return;
		}

		await ((Task)node).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		if (node.IsCompletedSuccessfully)
		{
			NetConfLiveNode started = await node;
			await started.Server.DisposeAsync();
		}
	}

	/// <summary>Gets the started server, starting it on the first call.</summary>
	/// <returns>The node.</returns>
	internal async Task<NetConfLiveNode> RequireAsync()
	{
		Task<NetConfLiveNode> node;
		lock (_sync)
		{
			_node ??= Task.Run(PrepareAsync, CancellationToken.None);
			node = _node;
		}

		return await node.WaitAsync(TestContext.Current.CancellationToken);
	}

	private static async Task<NetConfLiveNode> PrepareAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(CancellationToken.None);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine is reachable.");
		Assert.SkipUnless(
			await ImageExistsAsync(Image),
			$"The image '{Image}' is not in the local image store, and this tier never pulls. Pull it with: docker pull {DEFAULT_IMAGE}. Set {IMAGE_VARIABLE} to use another Netopeer2 image.");

		using CancellationTokenSource limit = new(_startDeadline);
		return await StartAsync(limit.Token);
	}

	private static async Task<bool> ImageExistsAsync(string reference)
	{
		using DockerClient client = new DockerClientBuilder().Build();
		try
		{
			_ = await client.Images.InspectImageAsync(reference);
			return true;
		}
		catch (DockerImageNotFoundException)
		{
			return false;
		}
	}

	private static async Task<NetConfLiveNode> StartAsync(CancellationToken cancellationToken)
	{
		DateTimeOffset now = DateTimeOffset.UtcNow;
		using RSA authorityKey = RSA.Create(2048);
		using X509Certificate2 authority = Authority(authorityKey, now);
		using RSA serverKey = RSA.Create(2048);
		using X509Certificate2 server = Leaf("CN=localhost", serverKey, authority, "1.3.6.1.5.5.7.3.1", now);
		using RSA clientKey = RSA.Create(2048);
		using X509Certificate2 client = Leaf("CN=netops", clientKey, authority, "1.3.6.1.5.5.7.3.2", now);

#pragma warning disable CA2000 // the container is disposed by the caller of the start, or here when the start fails
		IContainer container = new ContainerBuilder(Image)
			.WithImagePullPolicy(PullPolicy.Never)
			.WithPortBinding(NETCONF_TLS_PORT, assignRandomHostPort: true)
			.WithResourceMapping(Encoding.UTF8.GetBytes(SMOKE_MODULE), FilePath.Of("/smoke/nettiller-smoke.yang"))
			.WithResourceMapping(Encoding.UTF8.GetBytes(Keystore(server, serverKey)), FilePath.Of("/smoke/keystore.xml"))
			.WithResourceMapping(Encoding.UTF8.GetBytes(Truststore(authority)), FilePath.Of("/smoke/truststore.xml"))
			.WithResourceMapping(Encoding.UTF8.GetBytes(Listen(client)), FilePath.Of("/smoke/server.xml"))
			.WithEntrypoint("/bin/bash", "-c")
			.WithCommand(START_SCRIPT.ReplaceLineEndings("\n"))
			.WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(NETCONF_TLS_PORT))
			.Build();
#pragma warning restore CA2000
		try
		{
			await container.StartAsync(cancellationToken);
		}
		catch (Exception ex)
		{
			// The output of the setup says why the server did not listen. The keys of the run are in files and are not printed.
			(string output, string error) = await container.GetLogsAsync(ct: CancellationToken.None);
			await container.DisposeAsync();
			throw new InvalidOperationException($"The Netopeer2 container did not come up.\n{output}\n{error}", ex);
		}

		string keyPem = clientKey.ExportPkcs8PrivateKeyPem();
		DeviceTarget target = new(container.Hostname)
		{
			Port = container.GetMappedPublicPort(NETCONF_TLS_PORT),
			Credentials = new DeviceCredentials { Username = NETCONF_USER, ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = keyPem },
		};

		// The secrets of this run are the private keys: each base64 line of them, so that a part of a key would be found too.
		string[] secrets = [.. KeyLines(keyPem), .. KeyLines(serverKey.ExportPkcs8PrivateKeyPem())];
		return new NetConfLiveNode(target, Convert.ToBase64String(SHA256.HashData(server.PublicKey.ExportSubjectPublicKeyInfo())), secrets, container);
	}

	private static string Keystore(X509Certificate2 server, RSA key) => $"""
		<keystore xmlns="urn:ietf:params:xml:ns:yang:ietf-keystore">
			<asymmetric-keys>
				<asymmetric-key>
					<name>serverkey</name>
					<public-key-format xmlns:ct="urn:ietf:params:xml:ns:yang:ietf-crypto-types">ct:subject-public-key-info-format</public-key-format>
					<public-key>{Convert.ToBase64String(key.ExportSubjectPublicKeyInfo())}</public-key>
					<private-key-format xmlns:ct="urn:ietf:params:xml:ns:yang:ietf-crypto-types">ct:rsa-private-key-format</private-key-format>
					<cleartext-private-key>{Convert.ToBase64String(key.ExportRSAPrivateKey())}</cleartext-private-key>
					<certificates>
						<certificate>
							<name>servercert</name>
							<cert-data>{Convert.ToBase64String(server.RawData)}</cert-data>
						</certificate>
					</certificates>
				</asymmetric-key>
			</asymmetric-keys>
		</keystore>
		""";

	private static string Truststore(X509Certificate2 authority) => $"""
		<truststore xmlns="urn:ietf:params:xml:ns:yang:ietf-truststore">
			<certificate-bags>
				<certificate-bag>
					<name>cacerts</name>
					<certificate>
						<name>cacert</name>
						<cert-data>{Convert.ToBase64String(authority.RawData)}</cert-data>
					</certificate>
				</certificate-bag>
			</certificate-bags>
		</truststore>
		""";

	// The first octet of an RFC 7407 fingerprint names the hash: 04 is SHA-256.
	private static string Listen(X509Certificate2 client) => $"""
		<netconf-server xmlns="urn:ietf:params:xml:ns:yang:ietf-netconf-server">
			<listen>
				<endpoints>
					<endpoint>
						<name>default-tls</name>
						<tls>
							<tcp-server-parameters>
								<local-address>0.0.0.0</local-address>
							</tcp-server-parameters>
							<tls-server-parameters>
								<server-identity>
									<certificate>
										<central-keystore-reference>
											<asymmetric-key>serverkey</asymmetric-key>
											<certificate>servercert</certificate>
										</central-keystore-reference>
									</certificate>
								</server-identity>
								<client-authentication>
									<ca-certs>
										<central-truststore-reference>cacerts</central-truststore-reference>
									</ca-certs>
								</client-authentication>
							</tls-server-parameters>
							<netconf-server-parameters>
								<client-identity-mappings>
									<cert-to-name>
										<id>1</id>
										<fingerprint>04:{Convert.ToHexString(SHA256.HashData(client.RawData)).Chunk(2).Select(static pair => new string(pair)).Aggregate(static (left, right) => $"{left}:{right}")}</fingerprint>
										<map-type xmlns:x509c2n="urn:ietf:params:xml:ns:yang:ietf-x509-cert-to-name">x509c2n:specified</map-type>
										<name>{NETCONF_USER}</name>
									</cert-to-name>
								</client-identity-mappings>
							</netconf-server-parameters>
						</tls>
					</endpoint>
				</endpoints>
			</listen>
		</netconf-server>
		""";

	private static IEnumerable<string> KeyLines(string pem) =>
		pem.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(static line => !line.StartsWith('-'));

	private static X509Certificate2 Authority(RSA key, DateTimeOffset now)
	{
		CertificateRequest request = new("CN=netconf-smoke-authority", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
		return request.CreateSelfSigned(now.AddHours(-1), now.AddDays(2));
	}

	private static X509Certificate2 Leaf(string subject, RSA key, X509Certificate2 authority, string usage, DateTimeOffset now)
	{
		CertificateRequest request = new(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		SubjectAlternativeNameBuilder names = new();
		names.AddIpAddress(IPAddress.Loopback);
		names.AddDnsName("localhost");
		request.CertificateExtensions.Add(names.Build());
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
		return request.Create(authority, now.AddHours(-1), now.AddDays(1), RandomNumberGenerator.GetBytes(16));
	}
}
