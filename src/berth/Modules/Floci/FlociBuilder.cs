// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Floci;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class FlociBuilder : ContainerBuilder<FlociBuilder, FlociContainer, FlociConfiguration>
{
	/// <summary>
	/// The port that Floci listens on in the container.
	/// </summary>
	public const ushort FLOCI_PORT = 4566;

	/// <summary>
	/// The access key that a client can use.
	/// </summary>
	public const string ACCESS_KEY = "test";

	/// <summary>
	/// The secret key that a client can use.
	/// </summary>
	public const string SECRET_KEY = "test";

	/// <summary>
	/// The region that a client can use.
	/// </summary>
	public const string REGION = "us-east-1";

	/// <summary>
	/// Initializes a new instance of the <see cref="FlociBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>floci/floci:1.5.13@sha256:9cce05d44860a0074bffc8eaddafd4f468da66428f3e9fcb2db5d61266a3b9d4</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/floci/floci/tags" />.
	/// <include file="FlociBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public FlociBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FlociBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/floci/floci/tags" />.
	/// <include file="FlociBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public FlociBuilder(IImage image)
		: this(new FlociConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FlociBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private FlociBuilder(FlociConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override FlociConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override FlociContainer Build()
	{
		Validate();
		return new FlociContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override FlociBuilder Init()
	{
		return base.Init()
			.WithPortBinding(FLOCI_PORT, true)
			.WithConnectionStringProvider(() => new FlociConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/_floci/health").ForPort(FLOCI_PORT)));
	}

	/// <inheritdoc />
	protected override FlociBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new FlociConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override FlociBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new FlociConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override FlociBuilder Merge(FlociConfiguration oldValue, FlociConfiguration newValue)
	{
		return new FlociBuilder(new FlociConfiguration(oldValue, newValue));
	}
}
