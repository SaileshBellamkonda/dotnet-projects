// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Images;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>An OpenLDAP server with TLS, with a certificate authority made for the run.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class LdapServerFixture : IAsyncLifetime
{
	internal const string PASSWORD = "admin-6f20c9b1";

	private const string IMAGE = "goldbull-it-openldap";

	private const string SETUP = """
		set -e
		mkdir -p /tmp/ldap/db && cd /tmp/ldap
		openssl req -x509 -newkey rsa:2048 -nodes -days 2 -subj /CN=test-ca -keyout ca.key -out ca.crt 2>/dev/null
		openssl req -newkey rsa:2048 -nodes -subj /CN=ldap -keyout server.key -out server.csr 2>/dev/null
		printf 'subjectAltName=%s\nextendedKeyUsage=serverAuth\n' "$1" > ext
		openssl x509 -req -in server.csr -CA ca.crt -CAkey ca.key -CAcreateserial -days 2 -extfile ext -out server.crt 2>/dev/null
		cp ca.crt "$(openssl x509 -hash -noout -in ca.crt).0"
		cat > slapd.conf <<EOF
		include /etc/ldap/schema/core.schema
		include /etc/ldap/schema/cosine.schema
		include /etc/ldap/schema/inetorgperson.schema
		modulepath /usr/lib/ldap
		moduleload back_mdb
		TLSCACertificateFile /tmp/ldap/ca.crt
		TLSCertificateFile /tmp/ldap/server.crt
		TLSCertificateKeyFile /tmp/ldap/server.key
		sizelimit 500
		database mdb
		suffix "dc=example,dc=com"
		rootdn "cn=admin,dc=example,dc=com"
		rootpw admin-6f20c9b1
		directory /tmp/ldap/db
		EOF
		slapd -f slapd.conf -h 'ldap:/// ldaps:///'
		cat > seed.ldif <<EOF
		dn: dc=example,dc=com
		objectClass: dcObject
		objectClass: organization
		o: Example
		dc: example

		dn: ou=people,dc=example,dc=com
		objectClass: organizationalUnit
		ou: people

		dn: ou=groups,dc=example,dc=com
		objectClass: organizationalUnit
		ou: groups

		dn: cn=ann,ou=people,dc=example,dc=com
		objectClass: inetOrgPerson
		cn: ann
		sn: Lee
		mail: ann@example.com
		userPassword: secret-of-ann

		dn: cn=bob,ou=people,dc=example,dc=com
		objectClass: inetOrgPerson
		cn: bob
		sn: Ray

		dn: cn=staff,ou=groups,dc=example,dc=com
		objectClass: groupOfNames
		cn: staff
		member: cn=bob,ou=people,dc=example,dc=com

		dn: cn=unique,ou=groups,dc=example,dc=com
		objectClass: groupOfUniqueNames
		cn: unique
		uniqueMember: cn=bob,ou=people,dc=example,dc=com
		EOF
		for i in 1 2 3 4 5 6 7 8 9 10; do
			ldapadd -x -H ldap://127.0.0.1 -D cn=admin,dc=example,dc=com -w admin-6f20c9b1 -f seed.ldif >/dev/null && exit 0
			sleep 1
		done
		exit 1
		""";

	private IContainer? _container;
	private DirectoryInfo? _folder;
	private string? _skipReason;

	/// <summary>Gets the folder that holds the certificate authority of the server.</summary>
	internal string CertificateDirectory => _folder is null ? Skip<string>() : Path.Join(_folder.FullName, "trust");

	internal string Host => Container.Hostname;

	internal int Port => Container.GetMappedPublicPort(389);

	internal int TlsPort => Container.GetMappedPublicPort(636);

	private IContainer Container => _container ?? Skip<IContainer>();

	public async ValueTask InitializeAsync()
	{
		if (OperatingSystem.IsWindows())
		{
			_skipReason = "The tests trust a certificate directory, which Windows does not support.";
			return;
		}

		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(10));
		// A folder of its own, so that the build sends the Dockerfile only and not the output of the tests
		_folder = Directory.CreateTempSubdirectory("ldap-server-");
		string context = Directory.CreateDirectory(Path.Join(_folder.FullName, "image")).FullName;
		File.Copy(Path.Join(AppContext.BaseDirectory, "LdapServer.Dockerfile"), Path.Join(context, "Dockerfile"));
		// Tagged by the content of the Dockerfile, so that an image of an older one is not taken
		byte[] dockerfile = await File.ReadAllBytesAsync(Path.Join(context, "Dockerfile")).ConfigureAwait(false);
		string tag = Convert.ToHexStringLower(SHA256.HashData(dockerfile))[..12];
		IFutureDockerImage image = new ImageFromDockerfileBuilder()
			.WithName(IMAGE + ":" + tag)
			.WithDockerfileDirectory(context)
			.WithDockerfile("Dockerfile")
			.WithDeleteIfExists(false)
			.WithCleanUp(false)
			.Build();
		await image.CreateAsync(limit.Token).ConfigureAwait(false);

		_container = new ContainerBuilder(image)
			.WithPortBinding(389, assignRandomHostPort: true)
			.WithPortBinding(636, assignRandomHostPort: true)
			.Build();
		await _container.StartAsync(limit.Token).ConfigureAwait(false);

		string name = System.Net.IPAddress.TryParse(Host, out _) ? "IP:" + Host : "DNS:" + Host;
		_ = await ExecAsync(["bash", "-c", SETUP.ReplaceLineEndings("\n"), "setup", name], limit.Token).ConfigureAwait(false);

		string trust = Directory.CreateDirectory(CertificateDirectory).FullName;
		string hash = (await ExecAsync(["sh", "-c", "cd /tmp/ldap && ls *.0"], limit.Token).ConfigureAwait(false)).Trim();
		string authority = await ExecAsync(["cat", "/tmp/ldap/ca.crt"], limit.Token).ConfigureAwait(false);
		await File.WriteAllTextAsync(Path.Join(trust, "ca.crt"), authority, limit.Token).ConfigureAwait(false);
		await File.WriteAllTextAsync(Path.Join(trust, hash), authority, limit.Token).ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}

		_folder?.Delete(recursive: true);
	}

	private async Task<string> ExecAsync(IList<string> command, CancellationToken cancellationToken)
	{
		ExecResult result = await Container.ExecAsync(command, cancellationToken).ConfigureAwait(false);
		return result.ExitCode == 0 ? result.Stdout : throw new InvalidOperationException($"The setup of the server failed: {result.Stderr}");
	}

	private T Skip<T>()
	{
		Assert.Skip(_skipReason ?? "The LDAP server did not start.");
		throw new InvalidOperationException();
	}
}
