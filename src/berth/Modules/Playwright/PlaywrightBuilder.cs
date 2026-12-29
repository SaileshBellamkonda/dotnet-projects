// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Playwright;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class PlaywrightBuilder : ContainerBuilder<PlaywrightBuilder, PlaywrightContainer, PlaywrightConfiguration>
{
	/// <summary>
	/// The network alias of the Playwright container.
	/// </summary>
	public const string PLAYWRIGHT_NETWORK_ALIAS = "standalone-container";

	/// <summary>
	/// The port of the Playwright server in the container.
	/// </summary>
	public const ushort PLAYWRIGHT_PORT = 8080;

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaywrightBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/playwright:v1.55.1@sha256:2f29369043d81d6d69a815ceb80760f55e85f5020371ad06a4d996f18503ad1c</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/playwright/tags" />.
	/// <include file="PlaywrightBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PlaywrightBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaywrightBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/playwright/tags" />.
	/// <include file="PlaywrightBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PlaywrightBuilder(IImage image)
		: this(new PlaywrightConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaywrightBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private PlaywrightBuilder(PlaywrightConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override PlaywrightConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override PlaywrightContainer Build()
	{
		Validate();

		// Made here, so that the network follows the runtime that the builder names.
		var builder = DockerResourceConfiguration.Networks.Any() ? this : WithNetwork(CreateSidecarNetwork());
		return new PlaywrightContainer(builder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override PlaywrightBuilder Init()
	{
		return base.Init()
			.WithNetworkAliases(PLAYWRIGHT_NETWORK_ALIAS)
			.WithPortBinding(PLAYWRIGHT_PORT, true)
			.WithEntrypoint("/bin/sh", "-c")
			// Extract the Playwright version from the container at startup.
			.WithCommand("npx -y playwright@$(sed --quiet 's/.*\\\"driverVersion\\\": *\"\\([^\"]*\\)\".*/\\1/p' ms-playwright/.docker-info) run-server --host 0.0.0.0 --port " + PLAYWRIGHT_PORT)
				.WithConnectionStringProvider(() => new PlaywrightConnectionStringProvider())
				.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Listening on ws://.*:" + PLAYWRIGHT_PORT + "/"));
	}

	/// <inheritdoc />
	protected override PlaywrightBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PlaywrightConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PlaywrightBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PlaywrightConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PlaywrightBuilder Merge(PlaywrightConfiguration oldValue, PlaywrightConfiguration newValue)
	{
		return new PlaywrightBuilder(new PlaywrightConfiguration(oldValue, newValue));
	}
}
