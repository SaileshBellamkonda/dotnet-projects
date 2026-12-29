// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Temporal;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class TemporalBuilder : ContainerBuilder<TemporalBuilder, TemporalContainer, TemporalConfiguration>
{
	/// <summary>
	/// The port of the gRPC endpoint in the container.
	/// </summary>
	public const ushort TEMPORAL_GRPC_PORT = 7233;

	/// <summary>
	/// The port of the web interface and the HTTP API in the container.
	/// </summary>
	public const ushort TEMPORAL_HTTP_PORT = 8233;

	/// <summary>
	/// Initializes a new instance of the <see cref="TemporalBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>temporalio/temporal:1.5.1@sha256:597a5dbbcc6e7716b326dde4a51622d5ea0879eb0cf06ff8a94381361d0a987d</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/temporalio/temporal/tags" />.
	/// <include file="TemporalBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public TemporalBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TemporalBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/temporalio/temporal/tags" />.
	/// <include file="TemporalBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public TemporalBuilder(IImage image)
		: this(new TemporalConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TemporalBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private TemporalBuilder(TemporalConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override TemporalConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override TemporalContainer Build()
	{
		Validate();
		return new TemporalContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override TemporalBuilder Init()
	{
		return base.Init()
			.WithPortBinding(TEMPORAL_GRPC_PORT, true)
			.WithPortBinding(TEMPORAL_HTTP_PORT, true)
			.WithCommand("server", "start-dev", "--ip", "0.0.0.0")
			.WithConnectionStringProvider(() => new TemporalConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer()
				.UntilExternalTcpPortIsAvailable(TEMPORAL_GRPC_PORT)
				.UntilExternalTcpPortIsAvailable(TEMPORAL_HTTP_PORT)
				.UntilHttpRequestIsSucceeded(request =>
					request.ForPath("/api/v1/system-info").ForPort(TEMPORAL_HTTP_PORT)));
	}

	/// <inheritdoc />
	protected override TemporalBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new TemporalConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override TemporalBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new TemporalConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override TemporalBuilder Merge(TemporalConfiguration oldValue, TemporalConfiguration newValue)
	{
		return new TemporalBuilder(new TemporalConfiguration(oldValue, newValue));
	}
}
