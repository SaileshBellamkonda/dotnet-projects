// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Weaviate;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class WeaviateBuilder : ContainerBuilder<WeaviateBuilder, WeaviateContainer, WeaviateConfiguration>
{
	/// <summary>
	/// The port that the server listens on for HTTP requests in the container.
	/// </summary>
	public const ushort WEAVIATE_HTTP_PORT = 8080;

	/// <summary>
	/// The port that the server listens on for gRPC requests in the container.
	/// </summary>
	public const ushort WEAVIATE_GRPC_PORT = 50051;

	/// <summary>
	/// Initializes a new instance of the <see cref="WeaviateBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>semitechnologies/weaviate:1.26.14@sha256:be4afbbbb56bd35457076c5c01a5eb5d0aa544563706bd5477d4bfa68cc03a5c</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/semitechnologies/weaviate/tags" />.
	/// <include file="WeaviateBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public WeaviateBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WeaviateBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/semitechnologies/weaviate/tags" />.
	/// <include file="WeaviateBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public WeaviateBuilder(IImage image)
		: this(new WeaviateConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WeaviateBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private WeaviateBuilder(WeaviateConfiguration resourceConfiguration) : base(resourceConfiguration)
		=> DockerResourceConfiguration = resourceConfiguration;

	/// <inheritdoc />
	protected override WeaviateConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override WeaviateContainer Build()
	{
		Validate();
		return new WeaviateContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override WeaviateBuilder Init()
		=> base.Init()
			.WithPortBinding(WEAVIATE_HTTP_PORT, true)
			.WithPortBinding(WEAVIATE_GRPC_PORT, true)
			.WithEnvironment("AUTHENTICATION_ANONYMOUS_ACCESS_ENABLED", "true")
			.WithEnvironment("PERSISTENCE_DATA_PATH", "/var/lib/weaviate")
			.WithConnectionStringProvider(() => new WeaviateConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer()
				.UntilInternalTcpPortIsAvailable(WEAVIATE_HTTP_PORT)
				.UntilInternalTcpPortIsAvailable(WEAVIATE_GRPC_PORT)
				.UntilHttpRequestIsSucceeded(request =>
					request.ForPath("/v1/.well-known/ready").ForPort(WEAVIATE_HTTP_PORT)));

	/// <inheritdoc />
	protected override WeaviateBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		=> Merge(DockerResourceConfiguration, new WeaviateConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override WeaviateBuilder Clone(IContainerConfiguration resourceConfiguration)
		=> Merge(DockerResourceConfiguration, new WeaviateConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override WeaviateBuilder Merge(WeaviateConfiguration oldValue, WeaviateConfiguration newValue)
		=> new(new WeaviateConfiguration(oldValue, newValue));
}
