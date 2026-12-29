// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.AspireDashboard;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class AspireDashboardBuilder : ContainerBuilder<AspireDashboardBuilder, AspireDashboardContainer, AspireDashboardConfiguration>
{
	/// <summary>
	/// The port of the web interface in the container.
	/// </summary>
	public const ushort ASPIRE_DASHBOARD_HTTP_PORT = 18888;

	/// <summary>
	/// The port of the OTLP endpoint over gRPC in the container.
	/// </summary>
	public const ushort ASPIRE_DASHBOARD_OTLP_GRPC_PORT = 18889;

	/// <summary>
	/// The port of the OTLP endpoint over HTTP in the container.
	/// </summary>
	public const ushort ASPIRE_DASHBOARD_OTLP_HTTP_PORT = 18890;

	/// <summary>
	/// Initializes a new instance of the <see cref="AspireDashboardBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/dotnet/aspire-dashboard:13</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/microsoft/dotnet-aspire-dashboard" />.
	/// <include file="AspireDashboardBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public AspireDashboardBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AspireDashboardBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/microsoft/dotnet-aspire-dashboard" />.
	/// <include file="AspireDashboardBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public AspireDashboardBuilder(IImage image)
		: this(new AspireDashboardConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AspireDashboardBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private AspireDashboardBuilder(AspireDashboardConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override AspireDashboardConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override AspireDashboardContainer Build()
	{
		Validate();
		return new AspireDashboardContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override AspireDashboardBuilder Init()
	{
		return base.Init()
			.WithPortBinding(ASPIRE_DASHBOARD_HTTP_PORT, true)
			.WithPortBinding(ASPIRE_DASHBOARD_OTLP_GRPC_PORT, true)
			.WithPortBinding(ASPIRE_DASHBOARD_OTLP_HTTP_PORT, true)
			.WithEnvironment("DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS", "true")
			.WithConnectionStringProvider(() => new AspireDashboardConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPort(ASPIRE_DASHBOARD_HTTP_PORT)));
	}

	/// <inheritdoc />
	protected override AspireDashboardBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new AspireDashboardConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override AspireDashboardBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new AspireDashboardConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override AspireDashboardBuilder Merge(AspireDashboardConfiguration oldValue, AspireDashboardConfiguration newValue)
	{
		return new AspireDashboardBuilder(new AspireDashboardConfiguration(oldValue, newValue));
	}
}
