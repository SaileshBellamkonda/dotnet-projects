// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Grafana;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class GrafanaBuilder : ContainerBuilder<GrafanaBuilder, GrafanaContainer, GrafanaConfiguration>
{
	/// <summary>
	/// The port of the web interface and the HTTP API in the container.
	/// </summary>
	public const ushort GRAFANA_PORT = 3000;

	/// <summary>
	/// The default name of the administrator.
	/// </summary>
	public const string DEFAULT_USERNAME = "admin";

	/// <summary>
	/// The default password of the administrator.
	/// </summary>
	public const string DEFAULT_PASSWORD = "admin";

	/// <summary>
	/// Initializes a new instance of the <see cref="GrafanaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>grafana/grafana:12.2@sha256:d2ac2dae86601550e941f7e1c0b4b7e1f21fadebfa5956ba06fe0b3a64de7cf4</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/grafana/grafana/tags" />.
	/// <include file="GrafanaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public GrafanaBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GrafanaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/grafana/grafana/tags" />.
	/// <include file="GrafanaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public GrafanaBuilder(IImage image)
		: this(new GrafanaConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GrafanaBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private GrafanaBuilder(GrafanaConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override GrafanaConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Grafana username.
	/// </summary>
	/// <remarks>
	/// <include file="GrafanaBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The Grafana username.</param>
	/// <returns>A configured instance of <see cref="GrafanaBuilder" />.</returns>
	public GrafanaBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new GrafanaConfiguration(username: username))
			.WithEnvironment("GF_SECURITY_ADMIN_USER", username);
	}

	/// <summary>
	/// Sets the Grafana password.
	/// </summary>
	/// <remarks>
	/// <include file="GrafanaBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The Grafana password.</param>
	/// <returns>A configured instance of <see cref="GrafanaBuilder" />.</returns>
	public GrafanaBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new GrafanaConfiguration(password: password))
			.WithEnvironment("GF_SECURITY_ADMIN_PASSWORD", password);
	}

	/// <summary>
	/// Enables the anonymous access.
	/// </summary>
	/// <returns>A configured instance of <see cref="GrafanaBuilder" />.</returns>
	public GrafanaBuilder WithAnonymousAccessEnabled()
	{
		return WithEnvironment("GF_AUTH_ANONYMOUS_ENABLED", "true")
			.WithEnvironment("GF_AUTH_ANONYMOUS_ORG_ROLE", "Admin");
	}

	/// <inheritdoc />
	public override GrafanaContainer Build()
	{
		Validate();
		return new GrafanaContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override GrafanaBuilder Init()
	{
		return base.Init()
			.WithPortBinding(GRAFANA_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new GrafanaConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/api/health").ForPort(GRAFANA_PORT)));
	}

	/// <inheritdoc />
	protected override GrafanaBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new GrafanaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override GrafanaBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new GrafanaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override GrafanaBuilder Merge(GrafanaConfiguration oldValue, GrafanaConfiguration newValue)
	{
		return new GrafanaBuilder(new GrafanaConfiguration(oldValue, newValue));
	}
}
