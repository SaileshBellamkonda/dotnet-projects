// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.NetTiller.NetConfAndRestConf;

/// <summary>The Clixon example server. Its startup datastore is replaced by one with a TLS socket that authenticates the client by certificate.</summary>
internal static class RestConfServer
{
	/// <summary>The image, by digest.</summary>
	internal const string IMAGE = "clixon/hello@sha256:c9dd7d931191efa2e819fd2d20ec122cbfac086ebf02ca557345c5120cc3f386";

	/// <summary>The HTTPS port in the container.</summary>
	internal const int PORT = 443;

	/// <summary>The user name, which is the common name of the client certificate.</summary>
	internal const string USER = "netops";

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

	/// <summary>Builds the container; the caller starts and disposes it.</summary>
	/// <param name="certificates">The certificates of the run.</param>
	/// <returns>The container.</returns>
	internal static IContainer Build(RunCertificates certificates) => new ContainerBuilder(IMAGE)
		.WithPortBinding(PORT, assignRandomHostPort: true)
		.WithResourceMapping(Encoding.ASCII.GetBytes(certificates.Server.ExportCertificatePem()), FilePath.Of("/certs/server.pem"))
		.WithResourceMapping(Encoding.ASCII.GetBytes(certificates.ServerKey.ExportPkcs8PrivateKeyPem()), FilePath.Of("/certs/server.key"))
		.WithResourceMapping(Encoding.ASCII.GetBytes(certificates.Authority.ExportCertificatePem()), FilePath.Of("/certs/ca.pem"))
		.WithResourceMapping(Encoding.UTF8.GetBytes(STARTUP_DATASTORE), FilePath.Of("/usr/local/var/hello/startup_db"))
		.WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(PORT))
		.Build();
}
