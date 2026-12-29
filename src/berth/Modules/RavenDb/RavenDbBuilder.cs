// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RavenDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class RavenDbBuilder : ContainerBuilder<RavenDbBuilder, RavenDbContainer, RavenDbConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort RAVEN_DB_PORT = 8080;

	/// <summary>
	/// Initializes a new instance of the <see cref="RavenDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>ravendb/ravendb:5.4-ubuntu-latest@sha256:169bd94471f0692a1cc6c6c1cc0062fa109d9c5051d7c8e858da709ba9d44836</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/ravendb/ravendb/tags" />.
	/// <include file="RavenDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RavenDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RavenDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/ravendb/ravendb/tags" />.
	/// <include file="RavenDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RavenDbBuilder(IImage image)
		: this(new RavenDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RavenDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private RavenDbBuilder(RavenDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override RavenDbConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override RavenDbContainer Build()
	{
		Validate();
		return new RavenDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override RavenDbBuilder Init()
	{
		return base.Init()
			.WithPortBinding(RAVEN_DB_PORT, true)
			.WithConnectionStringProvider(() => new RavenDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server started"));
	}

	/// <inheritdoc />
	protected override RavenDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RavenDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RavenDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RavenDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RavenDbBuilder Merge(RavenDbConfiguration oldValue, RavenDbConfiguration newValue)
	{
		return new RavenDbBuilder(new RavenDbConfiguration(oldValue, newValue));
	}
}
