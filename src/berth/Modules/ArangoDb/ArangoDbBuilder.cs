// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ArangoDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ArangoDbBuilder : ContainerBuilder<ArangoDbBuilder, ArangoDbContainer, ArangoDbConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort ARANGO_DB_PORT = 8529;

	/// <summary>
	/// The name of the root user of the server.
	/// </summary>
	public const string DEFAULT_USERNAME = "root";

	/// <summary>
	/// The password of the root user unless another one is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "root";

	/// <summary>
	/// Initializes a new instance of the <see cref="ArangoDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>arangodb:3.12.15@sha256:057850a585157fb7d70817a39ee42242155780379573e5d8638d1f2ce593b38e</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/arangodb/tags" />.
	/// <include file="ArangoDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ArangoDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ArangoDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/arangodb/tags" />.
	/// <include file="ArangoDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ArangoDbBuilder(IImage image)
		: this(new ArangoDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ArangoDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ArangoDbBuilder(ArangoDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ArangoDbConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the ArangoDb password.
	/// </summary>
	/// <remarks>
	/// <include file="ArangoDbBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The ArangoDb password.</param>
	/// <returns>A configured instance of <see cref="ArangoDbBuilder" />.</returns>
	public ArangoDbBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new ArangoDbConfiguration(password: password))
			.WithEnvironment("ARANGO_ROOT_PASSWORD", password);
	}

	/// <inheritdoc />
	public override ArangoDbContainer Build()
	{
		Validate();
		return new ArangoDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ArangoDbBuilder Init()
	{
		return base.Init()
			.WithPortBinding(ARANGO_DB_PORT, true)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new ArangoDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Have fun!"));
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
	protected override ArangoDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ArangoDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ArangoDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ArangoDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ArangoDbBuilder Merge(ArangoDbConfiguration oldValue, ArangoDbConfiguration newValue)
	{
		return new ArangoDbBuilder(new ArangoDbConfiguration(oldValue, newValue));
	}
}
