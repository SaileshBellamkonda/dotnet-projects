// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Nats;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class NatsBuilder : ContainerBuilder<NatsBuilder, NatsContainer, NatsConfiguration>
{
	/// <summary>
	/// The port for clients in the container.
	/// </summary>
	public const ushort NATS_CLIENT_PORT = 4222;

	/// <summary>
	/// The port for cluster routes in the container.
	/// </summary>
	public const ushort NATS_CLUSTER_ROUTING_PORT = 6222;

	/// <summary>
	/// The port of the HTTP monitoring endpoint in the container.
	/// </summary>
	public const ushort NATS_HTTP_MANAGEMENT_PORT = 8222;

	/// <summary>
	/// Initializes a new instance of the <see cref="NatsBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>nats:2.9@sha256:00e8be056a52303b8462161e443d5dca02115cbbed7562da42943857a33bf385</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/nats/tags" />.
	/// <include file="NatsBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public NatsBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="NatsBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/nats/tags" />.
	/// <include file="NatsBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public NatsBuilder(IImage image)
		: this(new NatsConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="NatsBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private NatsBuilder(NatsConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override NatsConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Nats username.
	/// </summary>
	/// <param name="username">The Nats username.</param>
	/// <returns>A configured instance of <see cref="NatsBuilder" />.</returns>
	public NatsBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new NatsConfiguration(username: username))
			.WithCommand("--user", username);
	}

	/// <summary>
	/// Sets the Nats password.
	/// </summary>
	/// <param name="password">The Nats password.</param>
	/// <returns>A configured instance of <see cref="NatsBuilder" />.</returns>
	public NatsBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new NatsConfiguration(password: password))
			.WithCommand("--pass", password);
	}

	/// <inheritdoc />
	public override NatsContainer Build()
	{
		Validate();
		return new NatsContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override NatsBuilder Init()
	{
		return base.Init()
			.WithPortBinding(NATS_CLIENT_PORT, true)
			.WithPortBinding(NATS_HTTP_MANAGEMENT_PORT, true)
			.WithPortBinding(NATS_CLUSTER_ROUTING_PORT, true)
			.WithUsername(string.Empty)
			.WithPassword(string.Empty)
			.WithCommand("--http_port", NATS_HTTP_MANAGEMENT_PORT.ToString(CultureInfo.InvariantCulture))
			.WithCommand("--jetstream")
			.WithCommand("--debug")
			.WithCommand("--trace")
			.WithConnectionStringProvider(() => new NatsConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/healthz").ForPort(NATS_HTTP_MANAGEMENT_PORT)));
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		const string message = "Missing username or password. Both must be specified.";

		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Username, nameof(DockerResourceConfiguration.Username))
			.NotNull();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull();

		_ = Guard.Argument(DockerResourceConfiguration, "Credentials")
			.ThrowIf(argument => 1.Equals(new[] { argument.Value.Username, argument.Value.Password }.Count(string.IsNullOrWhiteSpace)), argument => new ArgumentException(message, argument.Name));
	}

	/// <inheritdoc />
	protected override NatsBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new NatsConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override NatsBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new NatsConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override NatsBuilder Merge(NatsConfiguration oldValue, NatsConfiguration newValue)
	{
		return new NatsBuilder(new NatsConfiguration(oldValue, newValue));
	}
}
