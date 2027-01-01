// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.NetTiller.NetConfAndRestConf;

/// <summary>A Netopeer2 server that listens for NETCONF over TLS. The image holds the built server only, so the container prepares the datastore before it starts it.</summary>
internal static class NetConfServer
{
	/// <summary>The image, by digest.</summary>
	internal const string IMAGE = "sysrepo/netopeer2@sha256:efc408c392a2970f211227ba3a79fe157281e3d2914b8c4298095e6be4f4fe91";

	/// <summary>The port of NETCONF over TLS in the container.</summary>
	internal const int PORT = 6513;

	/// <summary>The recovery user of the access control of the server, so that the sample may write.</summary>
	internal const string USER = "root";

	/// <summary>The namespace of the module of the sample.</summary>
	internal const string NAMESPACE = "urn:goldbull:sample:device";

	// A model of the sample, so that the writes depend on no module of the image.
	private const string MODULE = """
		module sample-device {
			namespace "urn:goldbull:sample:device";
			prefix sd;
			container system {
				leaf contact {
					type string;
				}
			}
		}
		""";

	private const string START_SCRIPT = """
		set -e
		export NP2_MODULE_PERMS=600
		export LN2_MODULE_DIR="$(dirname "$(find /usr/share -name 'ietf-netconf-server@*.yang' | head -n 1)")"
		export NP2_MODULE_DIR="$(dirname "$(find /usr/share -name 'netopeer-notifications@*.yang' | head -n 1)")"
		bash "$(find / -type f -name setup.sh -path '*netopeer2*/scripts/*' | head -n 1)"
		sysrepoctl -i /sample/sample-device.yang
		sysrepocfg --edit=/sample/keystore.xml -m ietf-keystore -d running -f xml
		sysrepocfg --edit=/sample/truststore.xml -m ietf-truststore -d running -f xml
		sysrepocfg --edit=/sample/server.xml -m ietf-netconf-server -d running -f xml
		exec netopeer2-server -d -v 2
		""";

	/// <summary>Builds the container; the caller starts and disposes it.</summary>
	/// <param name="certificates">The certificates of the run.</param>
	/// <returns>The container.</returns>
	internal static IContainer Build(RunCertificates certificates) => new ContainerBuilder(IMAGE)
		.WithPortBinding(PORT, assignRandomHostPort: true)
		.WithResourceMapping(Encoding.UTF8.GetBytes(MODULE), FilePath.Of("/sample/sample-device.yang"))
		.WithResourceMapping(Encoding.UTF8.GetBytes(Keystore(certificates)), FilePath.Of("/sample/keystore.xml"))
		.WithResourceMapping(Encoding.UTF8.GetBytes(Truststore(certificates)), FilePath.Of("/sample/truststore.xml"))
		.WithResourceMapping(Encoding.UTF8.GetBytes(Listen(certificates)), FilePath.Of("/sample/server.xml"))
		.WithEntrypoint("/bin/bash", "-c")
		.WithCommand(START_SCRIPT.ReplaceLineEndings("\n"))
		.WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(PORT))
		.Build();

	private static string Keystore(RunCertificates certificates) => $"""
		<keystore xmlns="urn:ietf:params:xml:ns:yang:ietf-keystore">
			<asymmetric-keys>
				<asymmetric-key>
					<name>serverkey</name>
					<public-key-format xmlns:ct="urn:ietf:params:xml:ns:yang:ietf-crypto-types">ct:subject-public-key-info-format</public-key-format>
					<public-key>{Convert.ToBase64String(certificates.ServerKey.ExportSubjectPublicKeyInfo())}</public-key>
					<private-key-format xmlns:ct="urn:ietf:params:xml:ns:yang:ietf-crypto-types">ct:rsa-private-key-format</private-key-format>
					<cleartext-private-key>{Convert.ToBase64String(certificates.ServerKey.ExportRSAPrivateKey())}</cleartext-private-key>
					<certificates>
						<certificate>
							<name>servercert</name>
							<cert-data>{Convert.ToBase64String(certificates.Server.RawData)}</cert-data>
						</certificate>
					</certificates>
				</asymmetric-key>
			</asymmetric-keys>
		</keystore>
		""";

	private static string Truststore(RunCertificates certificates) => $"""
		<truststore xmlns="urn:ietf:params:xml:ns:yang:ietf-truststore">
			<certificate-bags>
				<certificate-bag>
					<name>cacerts</name>
					<certificate>
						<name>cacert</name>
						<cert-data>{Convert.ToBase64String(certificates.Authority.RawData)}</cert-data>
					</certificate>
				</certificate-bag>
			</certificate-bags>
		</truststore>
		""";

	// The server maps the client certificate to the user; the first octet of the fingerprint names the hash, 04 for SHA-256 (RFC 7407).
	private static string Listen(RunCertificates certificates) => $"""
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
										<fingerprint>04:{string.Join(':', Convert.ToHexString(certificates.ClientSha256).Chunk(2).Select(static pair => new string(pair)))}</fingerprint>
										<map-type xmlns:x509c2n="urn:ietf:params:xml:ns:yang:ietf-x509-cert-to-name">x509c2n:specified</map-type>
										<name>{USER}</name>
									</cert-to-name>
								</client-identity-mappings>
							</netconf-server-parameters>
						</tls>
					</endpoint>
				</endpoints>
			</listen>
		</netconf-server>
		""";
}
