// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.CockroachDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class CockroachDbBuilder : ContainerBuilder<CockroachDbBuilder, CockroachDbContainer, CockroachDbConfiguration>
{
	/// <summary>
	/// The port that the server listens on for SQL connections in the container.
	/// </summary>
	public const ushort COCKROACH_DB_PORT = 26257;

	/// <summary>
	/// The port that the server listens on for HTTP requests in the container.
	/// </summary>
	public const ushort COCKROACH_DB_REST_PORT = 8080;

	/// <summary>
	/// The database that is used when none is set.
	/// </summary>
	public const string DEFAULT_DATABASE = "defaultdb";

	/// <summary>
	/// The user that is used when none is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "root";

	/// <summary>
	/// The password that is used when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "";

	/// <summary>
	/// Initializes a new instance of the <see cref="CockroachDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>cockroachdb/cockroach:latest-v23.1@sha256:498fd3fe0624f317551a16c9a0ac14c274b9ece1a174ae345f2d6cd81f4059df</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/cockroachdb/cockroach/tags" />.
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CockroachDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CockroachDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/cockroachdb/cockroach/tags" />.
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CockroachDbBuilder(IImage image)
		: this(new CockroachDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CockroachDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private CockroachDbBuilder(CockroachDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override CockroachDbConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the CockroachDb database.
	/// </summary>
	/// <remarks>
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='WithDatabase(System.String)']/*" />
	/// </remarks>
	/// <param name="database">The CockroachDb database.</param>
	/// <returns>A configured instance of <see cref="CockroachDbBuilder" />.</returns>
	public CockroachDbBuilder WithDatabase(string database)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(database: database))
			.WithEnvironment("COCKROACH_DATABASE", database);
	}

	/// <summary>
	/// Sets the CockroachDb username.
	/// </summary>
	/// <remarks>
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The CockroachDb username.</param>
	/// <returns>A configured instance of <see cref="CockroachDbBuilder" />.</returns>
	public CockroachDbBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(username: username))
			.WithEnvironment("COCKROACH_USER", username);
	}

	/// <summary>
	/// Sets the CockroachDb password.
	/// </summary>
	/// <remarks>
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The CockroachDb password.</param>
	/// <returns>A configured instance of <see cref="CockroachDbBuilder" />.</returns>
	public CockroachDbBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(password: password))
			.WithEnvironment("COCKROACH_PASSWORD", password);
	}

	/// <inheritdoc />
	public override CockroachDbContainer Build()
	{
		Validate();
		return new CockroachDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Init()
	{
		// The entrypoint of the image asks the new server whether the database and the user exist. Its client gives up after
		// 15 seconds and the script takes that for "no": creating what already exists then fails, and the container exits. A
		// first start can take longer than that, so the client gets more time. The server is ready once it accepts SQL, which
		// is later than the moment its health endpoint answers.
		return base.Init()
			.WithPortBinding(COCKROACH_DB_PORT, true)
			.WithPortBinding(COCKROACH_DB_REST_PORT, true)
			.WithDatabase(DEFAULT_DATABASE)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithEnvironment("COCKROACH_CONNECT_TIMEOUT", "120")
			.WithCommand("start-single-node")
			.WithCommand("--insecure")
			.WithConnectionStringProvider(() => new CockroachDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/health?ready=1").ForPort(COCKROACH_DB_REST_PORT)));
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull();
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Merge(CockroachDbConfiguration oldValue, CockroachDbConfiguration newValue)
	{
		return new CockroachDbBuilder(new CockroachDbConfiguration(oldValue, newValue));
	}
}
