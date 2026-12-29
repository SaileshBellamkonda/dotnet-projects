// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.InfluxDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class InfluxDbBuilder : ContainerBuilder<InfluxDbBuilder, InfluxDbContainer, InfluxDbConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort INFLUX_DB_PORT = 8086;

	/// <summary>
	/// The user that is created when none is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "username";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "password";

	/// <summary>
	/// The organization that is created when none is set.
	/// </summary>
	public const string DEFAULT_ORGANIZATION = "organization";

	/// <summary>
	/// The bucket that is created when none is set.
	/// </summary>
	public const string DEFAULT_BUCKET = "bucket";

	/// <summary>
	/// Initializes a new instance of the <see cref="InfluxDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>influxdb:2.7@sha256:b8d940ca9376f85118260f5b6bd236b8a00b1749c3350c5578d4cde8e27f31f2</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/influxdb/tags" />.
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public InfluxDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InfluxDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/influxdb/tags" />.
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public InfluxDbBuilder(IImage image)
		: this(new InfluxDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InfluxDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private InfluxDbBuilder(InfluxDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override InfluxDbConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the InfluxDb username.
	/// </summary>
	/// <remarks>
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The InfluxDb username.</param>
	/// <returns>A configured instance of <see cref="InfluxDbBuilder" />.</returns>
	public InfluxDbBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(username: username))
			.WithEnvironment("DOCKER_INFLUXDB_INIT_USERNAME", username);
	}

	/// <summary>
	/// Sets the InfluxDb password.
	/// </summary>
	/// <remarks>
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The InfluxDb password.</param>
	/// <returns>A configured instance of <see cref="InfluxDbBuilder" />.</returns>
	public InfluxDbBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(password: password))
			.WithEnvironment("DOCKER_INFLUXDB_INIT_PASSWORD", password);
	}

	/// <summary>
	/// Sets the InfluxDb organization.
	/// </summary>
	/// <remarks>
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='WithOrganization(System.String)']/*" />
	/// </remarks>
	/// <param name="organization">The InfluxDb organization.</param>
	/// <returns>A configured instance of <see cref="InfluxDbBuilder" />.</returns>
	public InfluxDbBuilder WithOrganization(string organization)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(organization: organization))
			.WithEnvironment("DOCKER_INFLUXDB_INIT_ORG", organization);
	}

	/// <summary>
	/// Sets the InfluxDb bucket.
	/// </summary>
	/// <remarks>
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='WithBucket(System.String)']/*" />
	/// </remarks>
	/// <param name="bucket">The InfluxDb bucket.</param>
	/// <returns>A configured instance of <see cref="InfluxDbBuilder" />.</returns>
	public InfluxDbBuilder WithBucket(string bucket)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(bucket: bucket))
			.WithEnvironment("DOCKER_INFLUXDB_INIT_BUCKET", bucket);
	}

	/// <summary>
	/// Sets the InfluxDb admin token.
	/// </summary>
	/// <remarks>
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='WithAdminToken(System.String)']/*" />
	/// </remarks>
	/// <param name="adminToken">The InfluxDb admin token.</param>
	/// <returns>A configured instance of <see cref="InfluxDbBuilder" />.</returns>
	public InfluxDbBuilder WithAdminToken(string adminToken)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(adminToken: adminToken))
			.WithEnvironment("DOCKER_INFLUXDB_INIT_ADMIN_TOKEN", adminToken);
	}

	/// <summary>
	/// Sets the InfluxDb retention.
	/// </summary>
	/// <remarks>
	/// <include file="InfluxDbBuilder.Generated.xml" path="doc/member[@name='WithRetention(System.String)']/*" />
	/// </remarks>
	/// <param name="retention">The InfluxDb retention.</param>
	/// <returns>A configured instance of <see cref="InfluxDbBuilder" />.</returns>
	public InfluxDbBuilder WithRetention(string retention)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(retention: retention))
			.WithEnvironment("DOCKER_INFLUXDB_INIT_RETENTION", retention);
	}

	/// <inheritdoc />
	public override InfluxDbContainer Build()
	{
		Validate();
		return new InfluxDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override InfluxDbBuilder Init()
	{
		return base.Init()
			.WithPortBinding(INFLUX_DB_PORT, true)
			.WithEnvironment("DOCKER_INFLUXDB_INIT_MODE", "setup")
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithOrganization(DEFAULT_ORGANIZATION)
			.WithBucket(DEFAULT_BUCKET)
			.WithConnectionStringProvider(() => new InfluxDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPort(INFLUX_DB_PORT).ForPath("/ping").ForStatusCode(HttpStatusCode.NoContent)));
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Username, nameof(DockerResourceConfiguration.Username))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Organization, nameof(DockerResourceConfiguration.Organization))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Bucket, nameof(DockerResourceConfiguration.Bucket))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override InfluxDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override InfluxDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new InfluxDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override InfluxDbBuilder Merge(InfluxDbConfiguration oldValue, InfluxDbConfiguration newValue)
	{
		return new InfluxDbBuilder(new InfluxDbConfiguration(oldValue, newValue));
	}
}
