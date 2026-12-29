// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.PostgreSql;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class PostgreSqlBuilder : ContainerBuilder<PostgreSqlBuilder, PostgreSqlContainer, PostgreSqlConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort POSTGRESQL_PORT = 5432;

	/// <summary>
	/// The database that is created when none is set.
	/// </summary>
	public const string DEFAULT_DATABASE = "postgres";

	/// <summary>
	/// The user that is created when none is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "postgres";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "postgres";

	private const string MAPPED_CERTIFICATE_DIRECTORY_PATH = "/etc/ssl/postgresql";

	private const string MAPPED_CERTIFICATE_FILE_PATH = MAPPED_CERTIFICATE_DIRECTORY_PATH + "/server.crt";

	private const string MAPPED_CERTIFICATE_KEY_FILE_PATH = MAPPED_CERTIFICATE_DIRECTORY_PATH + "/server.key";

	private const string MAPPED_CA_CERTIFICATE_FILE_PATH = MAPPED_CERTIFICATE_DIRECTORY_PATH + "/root.crt";

	private const string CERTIFICATE_DIRECTORY_PATH = "/var/run/postgresql/ssl";

	private const string CERTIFICATE_FILE_PATH = CERTIFICATE_DIRECTORY_PATH + "/server.crt";

	private const string CERTIFICATE_KEY_FILE_PATH = CERTIFICATE_DIRECTORY_PATH + "/server.key";

	private const string CA_CERTIFICATE_FILE_PATH = CERTIFICATE_DIRECTORY_PATH + "/root.crt";

	private const string SSL_ENTRYPOINT_SCRIPT = "install -d " + CERTIFICATE_DIRECTORY_PATH + "; install -m 600 " + MAPPED_CERTIFICATE_DIRECTORY_PATH + "/* " + CERTIFICATE_DIRECTORY_PATH + "; if [ \"$(id -u)\" = 0 ]; then chown -R postgres " + CERTIFICATE_DIRECTORY_PATH + "; fi; exec docker-entrypoint.sh \"$@\"";

	/// <summary>
	/// Initializes a new instance of the <see cref="PostgreSqlBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>postgres:15.1@sha256:02547253a07e6edd0c070caba1d2a019b7dc7df98b948dc9a909e1808eb77024</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/postgres/tags" />.
	/// <include file="PostgreSqlBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PostgreSqlBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PostgreSqlBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/postgres/tags" />.
	/// <include file="PostgreSqlBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PostgreSqlBuilder(IImage image)
		: this(new PostgreSqlConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PostgreSqlBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private PostgreSqlBuilder(PostgreSqlConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override PostgreSqlConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the PostgreSql database.
	/// </summary>
	/// <remarks>
	/// <include file="PostgreSqlBuilder.Generated.xml" path="doc/member[@name='WithDatabase(System.String)']/*" />
	/// </remarks>
	/// <param name="database">The PostgreSql database.</param>
	/// <returns>A configured instance of <see cref="PostgreSqlBuilder" />.</returns>
	public PostgreSqlBuilder WithDatabase(string database)
	{
		return Merge(DockerResourceConfiguration, new PostgreSqlConfiguration(database: database))
			.WithEnvironment("POSTGRES_DB", database);
	}

	/// <summary>
	/// Sets the PostgreSql username.
	/// </summary>
	/// <remarks>
	/// <include file="PostgreSqlBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The PostgreSql username.</param>
	/// <returns>A configured instance of <see cref="PostgreSqlBuilder" />.</returns>
	public PostgreSqlBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new PostgreSqlConfiguration(username: username))
			.WithEnvironment("POSTGRES_USER", username);
	}

	/// <summary>
	/// Sets the PostgreSql password.
	/// </summary>
	/// <remarks>
	/// <include file="PostgreSqlBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The PostgreSql password.</param>
	/// <returns>A configured instance of <see cref="PostgreSqlBuilder" />.</returns>
	public PostgreSqlBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new PostgreSqlConfiguration(password: password))
			.WithEnvironment("POSTGRES_PASSWORD", password);
	}

	/// <summary>
	/// Enables SSL for PostgreSql.
	/// </summary>
	/// <param name="certificateFilePath">The SSL certificate file.</param>
	/// <param name="certificateKeyFilePath">The SSL certificate private key file.</param>
	/// <returns>A configured instance of <see cref="PostgreSqlBuilder" />.</returns>
	public override PostgreSqlBuilder WithSsl(FilePath certificateFilePath, FilePath certificateKeyFilePath)
	{
		var sslCertificate = new SslCertificate(certificateFilePath, certificateKeyFilePath);
		return Merge(DockerResourceConfiguration, new PostgreSqlConfiguration(sslCertificate: sslCertificate));
	}

	/// <summary>
	/// Enables SSL for PostgreSql.
	/// </summary>
	/// <param name="certificateFilePath">The SSL certificate file.</param>
	/// <param name="certificateKeyFilePath">The SSL certificate private key file.</param>
	/// <param name="caCertificateFilePath">The CA certificate file.</param>
	/// <returns>A configured instance of <see cref="PostgreSqlBuilder" />.</returns>
	public PostgreSqlBuilder WithSsl(string certificateFilePath, string certificateKeyFilePath, string caCertificateFilePath)
	{
		return WithSsl(FilePath.Of(certificateFilePath), FilePath.Of(certificateKeyFilePath), FilePath.Of(caCertificateFilePath));
	}

	/// <summary>
	/// Enables SSL for PostgreSql.
	/// </summary>
	/// <param name="certificateFilePath">The SSL certificate file.</param>
	/// <param name="certificateKeyFilePath">The SSL certificate private key file.</param>
	/// <param name="caCertificateFilePath">The CA certificate file.</param>
	/// <returns>A configured instance of <see cref="PostgreSqlBuilder" />.</returns>
	public PostgreSqlBuilder WithSsl(FilePath certificateFilePath, FilePath certificateKeyFilePath, FilePath caCertificateFilePath)
	{
		var sslCertificate = new SslCertificate(certificateFilePath, certificateKeyFilePath, caCertificateFilePath);
		return Merge(DockerResourceConfiguration, new PostgreSqlConfiguration(sslCertificate: sslCertificate));
	}

	/// <inheritdoc />
	public override PostgreSqlContainer Build()
	{
		Validate();

		var postgreSqlBuilder = this;

		var sslCertificate = DockerResourceConfiguration.SslCertificate;

		if (DockerResourceConfiguration.TlsEnabled)
		{
			postgreSqlBuilder = postgreSqlBuilder
				.WithResourceMapping(sslCertificate!.CertificateFilePath, FilePath.Of(MAPPED_CERTIFICATE_FILE_PATH))
				.WithResourceMapping(sslCertificate.CertificateKeyFilePath, FilePath.Of(MAPPED_CERTIFICATE_KEY_FILE_PATH))
				.WithCommand("-c", "ssl=on")
				.WithCommand("-c", "ssl_cert_file=" + CERTIFICATE_FILE_PATH)
				.WithCommand("-c", "ssl_key_file=" + CERTIFICATE_KEY_FILE_PATH);
		}

		if (DockerResourceConfiguration.TlsEnabled && sslCertificate!.CaCertificateFilePath.HasValue)
		{
			postgreSqlBuilder = postgreSqlBuilder
				.WithResourceMapping(sslCertificate.CaCertificateFilePath.Value, FilePath.Of(MAPPED_CA_CERTIFICATE_FILE_PATH))
				.WithCommand("-c", "ssl_ca_file=" + CA_CERTIFICATE_FILE_PATH);
		}

		if (DockerResourceConfiguration.TlsEnabled && DockerResourceConfiguration.Entrypoint == null)
		{
			// PostgreSql only accepts a private key that is owned by the user
			// that runs the server (permissions 0600 or less) or by root
			// (permissions 0640 or less, read through a group).
			// The user ID and the group ID differ between images (e.g., Debian
			// and Alpine) and configurations (e.g., a non-root user).
			// Copy the certificates as the user that starts the container into
			// a subdirectory of the socket directory, which this user can write
			// to, and change the owner if the entrypoint of the image drops
			// the root privileges.
			postgreSqlBuilder = postgreSqlBuilder
				.WithEntrypoint("/bin/sh", "-ec", SSL_ENTRYPOINT_SCRIPT, "--");
		}

		// By default, the base builder waits until the container is running. However, for PostgreSql, a more advanced waiting strategy is necessary that requires access to the configured database and username.
		// If the user does not provide a custom waiting strategy, append the default PostgreSql waiting strategy.
		postgreSqlBuilder = DockerResourceConfiguration.WaitStrategies.Count() > 1 ? postgreSqlBuilder : postgreSqlBuilder.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new WaitUntil(DockerResourceConfiguration)));
		return new PostgreSqlContainer(postgreSqlBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override PostgreSqlBuilder Init()
	{
		return base.Init()
			.WithPortBinding(POSTGRESQL_PORT, true)
			.WithDatabase(DEFAULT_DATABASE)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			// Disable durability: https://www.postgresql.org/docs/current/non-durability.html.
			.WithCommand("-c", "fsync=off")
			.WithCommand("-c", "full_page_writes=off")
			.WithCommand("-c", "synchronous_commit=off")
			.WithConnectionStringProvider(() => new PostgreSqlConnectionStringProvider());
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override PostgreSqlBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PostgreSqlConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PostgreSqlBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PostgreSqlConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PostgreSqlBuilder Merge(PostgreSqlConfiguration oldValue, PostgreSqlConfiguration newValue)
	{
		return new PostgreSqlBuilder(new PostgreSqlConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Waits until <c>pg_isready</c> reports that the database accepts connections.
	/// </summary>
	private sealed class WaitUntil : IWaitUntil
	{
		private readonly IList<string> _command;

		/// <summary>
		/// Initializes a new instance of the <see cref="WaitUntil" /> class.
		/// </summary>
		/// <param name="configuration">The container configuration.</param>
		public WaitUntil(PostgreSqlConfiguration configuration)
		{
			// Explicitly specify the host to ensure readiness only after the initdb scripts have executed, and the server is listening on TCP/IP.
			_command = new List<string> { "pg_isready", "--host", "localhost", "--dbname", configuration.Database, "--username", configuration.Username };
		}

		/// <summary>
		/// Checks whether the database is ready and accepts connections or not.
		/// </summary>
		/// <remarks>
		/// The wait strategy uses <a href="https://www.postgresql.org/docs/current/app-pg-isready.html">pg_isready</a> to check the connection status of PostgreSql.
		/// </remarks>
		/// <param name="container">The starting container instance.</param>
		/// <returns>Task that completes and returns true when the database is ready and accepts connections, otherwise false.</returns>
		/// <exception cref="NotSupportedException">Thrown when the PostgreSql image does not contain <c>pg_isready</c>.</exception>
		public async Task<bool> UntilAsync(IContainer container)
		{
			var execResult = await container.ExecAsync(_command)
				.ConfigureAwait(false);

			if (execResult.Stderr.Contains("pg_isready was not found", StringComparison.Ordinal))
			{
				throw new NotSupportedException($"The '{container.Image.FullName}' image does not contain: pg_isready. Please use 'postgres:9.3' onwards.");
			}

			return 0L.Equals(execResult.ExitCode);
		}
	}
}
