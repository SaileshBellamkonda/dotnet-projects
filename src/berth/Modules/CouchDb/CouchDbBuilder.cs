// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.CouchDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class CouchDbBuilder : ContainerBuilder<CouchDbBuilder, CouchDbContainer, CouchDbConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort COUCH_DB_PORT = 5984;

	/// <summary>
	/// The username unless another one is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "couchdb";

	/// <summary>
	/// The password unless another one is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "couchdb";

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>couchdb:3.3@sha256:307a3f5276f64c0db28f226b7b5c180b8f2c851afa681cfb4fbb1b1fe7fd5587</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/couchdb/tags" />.
	/// <include file="CouchDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CouchDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/couchdb/tags" />.
	/// <include file="CouchDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CouchDbBuilder(IImage image)
		: this(new CouchDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private CouchDbBuilder(CouchDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override CouchDbConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the CouchDb username.
	/// </summary>
	/// <remarks>
	/// <include file="CouchDbBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The CouchDb username.</param>
	/// <returns>A configured instance of <see cref="CouchDbBuilder" />.</returns>
	public CouchDbBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new CouchDbConfiguration(username: username))
			.WithEnvironment("COUCHDB_USER", username);
	}

	/// <summary>
	/// Sets the CouchDb password.
	/// </summary>
	/// <remarks>
	/// <include file="CouchDbBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The CouchDb password.</param>
	/// <returns>A configured instance of <see cref="CouchDbBuilder" />.</returns>
	public CouchDbBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new CouchDbConfiguration(password: password))
			.WithEnvironment("COUCHDB_PASSWORD", password);
	}

	/// <inheritdoc />
	public override CouchDbContainer Build()
	{
		Validate();
		return new CouchDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override CouchDbBuilder Init()
	{
		return base.Init()
			.WithPortBinding(COUCH_DB_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new CouchDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/").ForPort(COUCH_DB_PORT)));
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
	}

	/// <inheritdoc />
	protected override CouchDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CouchDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CouchDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CouchDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CouchDbBuilder Merge(CouchDbConfiguration oldValue, CouchDbConfiguration newValue)
	{
		return new CouchDbBuilder(new CouchDbConfiguration(oldValue, newValue));
	}
}
