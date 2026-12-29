// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ActiveMq;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ArtemisBuilder : ContainerBuilder<ArtemisBuilder, ArtemisContainer, ActiveMqConfiguration>
{
	/// <summary>
	/// The port of the broker protocols in the container.
	/// </summary>
	public const ushort ARTEMIS_MAIN_PORT = 61616;

	/// <summary>
	/// The port of the web console in the container.
	/// </summary>
	public const ushort ARTEMIS_CONSOLE_PORT = 8161;

	/// <summary>
	/// The default name of the user.
	/// </summary>
	public const string DEFAULT_USERNAME = "artemis";

	/// <summary>
	/// The default password of the user.
	/// </summary>
	public const string DEFAULT_PASSWORD = "artemis";

	/// <summary>
	/// Initializes a new instance of the <see cref="ArtemisBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>apache/artemis:2.58.0@sha256:6ab6342e05768a6b174b5c55fd0bf89276e69709f217f52cb5b5344e25d1aa6f</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/apache/artemis/tags" />.
	/// <include file="ArtemisBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ArtemisBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ArtemisBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/apache/artemis/tags" />.
	/// <include file="ArtemisBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ArtemisBuilder(IImage image)
		: this(new ActiveMqConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ArtemisBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ArtemisBuilder(ActiveMqConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ActiveMqConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Artemis username.
	/// </summary>
	/// <remarks>
	/// <include file="ArtemisBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The Artemis username.</param>
	/// <returns>A configured instance of <see cref="ArtemisBuilder" />.</returns>
	public ArtemisBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new ActiveMqConfiguration(username: username))
			.WithEnvironment("ARTEMIS_USER", username);
	}

	/// <summary>
	/// Sets the Artemis password.
	/// </summary>
	/// <remarks>
	/// <include file="ArtemisBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The Artemis password.</param>
	/// <returns>A configured instance of <see cref="ArtemisBuilder" />.</returns>
	public ArtemisBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new ActiveMqConfiguration(password: password))
			.WithEnvironment("ARTEMIS_PASSWORD", password);
	}

	/// <inheritdoc />
	public override ArtemisContainer Build()
	{
		Validate();
		return new ArtemisContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ArtemisBuilder Init()
	{
		return base.Init()
			.WithPortBinding(ARTEMIS_MAIN_PORT, true)
			.WithPortBinding(ARTEMIS_CONSOLE_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new ActiveMqConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("HTTP Server started"));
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
	protected override ArtemisBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ActiveMqConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ArtemisBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ActiveMqConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ArtemisBuilder Merge(ActiveMqConfiguration oldValue, ActiveMqConfiguration newValue)
	{
		return new ArtemisBuilder(new ActiveMqConfiguration(oldValue, newValue));
	}
}
