// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RabbitMq;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class RabbitMqBuilder : ContainerBuilder<RabbitMqBuilder, RabbitMqContainer, RabbitMqConfiguration>
{
	/// <summary>
	/// The port of the AMQP protocol in the container.
	/// </summary>
	public const ushort RABBIT_MQ_PORT = 5672;

	/// <summary>
	/// The default name of the user.
	/// </summary>
	public const string DEFAULT_USERNAME = "rabbitmq";

	/// <summary>
	/// The default password of the user.
	/// </summary>
	public const string DEFAULT_PASSWORD = "rabbitmq";

	/// <summary>
	/// Initializes a new instance of the <see cref="RabbitMqBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>rabbitmq:3.11@sha256:d3a929ba16d0da7f3e495949139f73ee1c79ad4f87821ce8b43514f2c376d4fd</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/rabbitmq/tags" />.
	/// <include file="RabbitMqBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RabbitMqBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RabbitMqBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/rabbitmq/tags" />.
	/// <include file="RabbitMqBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RabbitMqBuilder(IImage image)
		: this(new RabbitMqConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RabbitMqBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private RabbitMqBuilder(RabbitMqConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override RabbitMqConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the RabbitMq username.
	/// </summary>
	/// <remarks>
	/// <include file="RabbitMqBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The RabbitMq username.</param>
	/// <returns>A configured instance of <see cref="RabbitMqBuilder" />.</returns>
	public RabbitMqBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new RabbitMqConfiguration(username: username))
			.WithEnvironment("RABBITMQ_DEFAULT_USER", username);
	}

	/// <summary>
	/// Sets the RabbitMq password.
	/// </summary>
	/// <remarks>
	/// <include file="RabbitMqBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The RabbitMq password.</param>
	/// <returns>A configured instance of <see cref="RabbitMqBuilder" />.</returns>
	public RabbitMqBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new RabbitMqConfiguration(password: password))
			.WithEnvironment("RABBITMQ_DEFAULT_PASS", password);
	}

	/// <inheritdoc />
	public override RabbitMqContainer Build()
	{
		Validate();
		return new RabbitMqContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override RabbitMqBuilder Init()
	{
		return base.Init()
			.WithPortBinding(RABBIT_MQ_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new RabbitMqConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"));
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
	protected override RabbitMqBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RabbitMqConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RabbitMqBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RabbitMqConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RabbitMqBuilder Merge(RabbitMqConfiguration oldValue, RabbitMqConfiguration newValue)
	{
		return new RabbitMqBuilder(new RabbitMqConfiguration(oldValue, newValue));
	}
}
