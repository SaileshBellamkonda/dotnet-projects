// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Toxiproxy;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ToxiproxyBuilder : ContainerBuilder<ToxiproxyBuilder, ToxiproxyContainer, ToxiproxyConfiguration>
{
	/// <summary>
	/// The port of the HTTP API in the container.
	/// </summary>
	public const ushort TOXIPROXY_CONTROL_PORT = 8474;

	/// <summary>
	/// The first port that a proxy can listen on.
	/// </summary>
	public const ushort FIRST_PROXIED_PORT = 8666;

	/// <summary>
	/// The end of the range of proxy ports, which is not published itself.
	/// </summary>
	public const ushort LAST_PROXIED_PORT = 8666 + 32;

	/// <summary>
	/// Initializes a new instance of the <see cref="ToxiproxyBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>ghcr.io/shopify/toxiproxy:2.12.0@sha256:9378ed52a28bc50edc1350f936f518f31fa95f0d15917d6eb40b8e376d1a214e</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://github.com/Shopify/toxiproxy/pkgs/container/toxiproxy" />.
	/// <include file="ToxiproxyBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ToxiproxyBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ToxiproxyBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://github.com/Shopify/toxiproxy/pkgs/container/toxiproxy" />.
	/// <include file="ToxiproxyBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ToxiproxyBuilder(IImage image)
		: this(new ToxiproxyConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ToxiproxyBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ToxiproxyBuilder(ToxiproxyConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ToxiproxyConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override ToxiproxyContainer Build()
	{
		Validate();
		return new ToxiproxyContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ToxiproxyBuilder Init()
	{
		const int count = LAST_PROXIED_PORT - FIRST_PROXIED_PORT;

		var toxiproxyBuilder = base.Init()
			.WithPortBinding(TOXIPROXY_CONTROL_PORT, true)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/version").ForPort(TOXIPROXY_CONTROL_PORT)));

		// Allows up to 32 ports to be proxied (arbitrary value). The ports are
		// exposed here, but whether Toxiproxy listens on them is controlled at
		// runtime when configuring the proxy.
		return Enumerable.Range(FIRST_PROXIED_PORT, count)
			.Aggregate(toxiproxyBuilder, (builder, port) =>
				builder.WithPortBinding(port, true));
	}

	/// <inheritdoc />
	protected override ToxiproxyBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ToxiproxyConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ToxiproxyBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ToxiproxyConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ToxiproxyBuilder Merge(ToxiproxyConfiguration oldValue, ToxiproxyConfiguration newValue)
	{
		return new ToxiproxyBuilder(new ToxiproxyConfiguration(oldValue, newValue));
	}
}
