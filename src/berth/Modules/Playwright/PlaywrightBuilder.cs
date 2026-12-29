// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Playwright;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
public sealed class PlaywrightBuilder : ContainerBuilder<PlaywrightBuilder, PlaywrightContainer, PlaywrightConfiguration>
{
	/// <summary>
	/// The network alias of the Playwright container.
	/// </summary>
	public const string PlaywrightNetworkAlias = "standalone-container";

	/// <summary>
	/// The image of the obsolete parameterless constructor.
	/// </summary>
	[Obsolete("This constant is obsolete and will be removed in the future. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	public const string PlaywrightImage = "mcr.microsoft.com/playwright:v1.55.1";

	/// <summary>
	/// The port of the Playwright server in the container.
	/// </summary>
	public const ushort PlaywrightPort = 8080;

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaywrightBuilder" /> class.
	/// </summary>
	[Obsolete("This parameterless constructor is obsolete and will be removed. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	[ExcludeFromCodeCoverage]
	public PlaywrightBuilder()
		: this(PlaywrightImage)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaywrightBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/playwright:v1.55.1</c>).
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
			.WithNetworkAliases(PlaywrightNetworkAlias)
			.WithPortBinding(PlaywrightPort, true)
			.WithEntrypoint("/bin/sh", "-c")
			// Extract the Playwright version from the container at startup.
			.WithCommand("npx -y playwright@$(sed --quiet 's/.*\\\"driverVersion\\\": *\"\\([^\"]*\\)\".*/\\1/p' ms-playwright/.docker-info) run-server --host 0.0.0.0 --port " + PlaywrightPort)
				.WithConnectionStringProvider(() => new PlaywrightConnectionStringProvider())
				.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Listening on ws://.*:" + PlaywrightPort + "/"));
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
