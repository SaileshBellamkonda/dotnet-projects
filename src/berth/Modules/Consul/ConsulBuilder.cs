// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Consul;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ConsulBuilder : ContainerBuilder<ConsulBuilder, ConsulContainer, ConsulConfiguration>
{
	/// <summary>
	/// The port of the HTTP API in the container.
	/// </summary>
	public const int CONSUL_HTTP_PORT = 8500;

	/// <summary>
	/// The port of the gRPC API in the container.
	/// </summary>
	public const int CONSUL_GRPC_PORT = 8502;

	/// <summary>
	/// Initializes a new instance of the <see cref="ConsulBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>consul:1.15@sha256:10084bbbed746968b0b9f8edab2f8552e44f117e35b88153a5e0a3ad1e15aa1a</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/hashicorp/consul/tags" />.
	/// <include file="ConsulBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ConsulBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ConsulBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/hashicorp/consul/tags" />.
	/// <include file="ConsulBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ConsulBuilder(IImage image)
		: this(new ConsulConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ConsulBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ConsulBuilder(ConsulConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ConsulConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override ConsulContainer Build()
	{
		Validate();
		return new ConsulContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ConsulBuilder Init()
	{
		return base.Init()
			.WithPortBinding(CONSUL_HTTP_PORT, true)
			.WithPortBinding(CONSUL_GRPC_PORT, true)
			.WithCommand("agent", "-dev", "-client", "0.0.0.0")
			.WithCreateParameterModifier(cmd => cmd.HostConfig.CapAdd = ["IPC_LOCK"])
			.WithConnectionStringProvider(() => new ConsulConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/v1/status/leader").ForPort(CONSUL_HTTP_PORT)));
	}

	/// <inheritdoc />
	protected override ConsulBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ConsulConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ConsulBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ConsulConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ConsulBuilder Merge(ConsulConfiguration oldValue, ConsulConfiguration newValue)
	{
		return new ConsulBuilder(new ConsulConfiguration(oldValue, newValue));
	}
}
