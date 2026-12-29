// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Papercut;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class PapercutBuilder : ContainerBuilder<PapercutBuilder, PapercutContainer, PapercutConfiguration>
{
	/// <summary>
	/// The port of the SMTP server in the container.
	/// </summary>
	public const ushort SMTP_PORT = 2525;

	/// <summary>
	/// The port of the web interface and the API in the container.
	/// </summary>
	public const ushort HTTP_PORT = 8080;

	/// <summary>
	/// Initializes a new instance of the <see cref="PapercutBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>changemakerstudiosus/papercut-smtp:7.0@sha256:edaad598b6d2f84e73e9f7f7f3e05f04da54677643664854c7a141fabd5835f7</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/changemakerstudiosus/papercut-smtp/tags" />.
	/// <include file="PapercutBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PapercutBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PapercutBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/changemakerstudiosus/papercut-smtp/tags" />.
	/// <include file="PapercutBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PapercutBuilder(IImage image)
		: this(new PapercutConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PapercutBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private PapercutBuilder(PapercutConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override PapercutConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override PapercutContainer Build()
	{
		Validate();
		return new PapercutContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override PapercutBuilder Init()
	{
		return base.Init()
			.WithPortBinding(SMTP_PORT, true)
			.WithPortBinding(HTTP_PORT, true)
			.WithConnectionStringProvider(() => new PapercutConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/health").ForPort(HTTP_PORT).ForResponseMessageMatching(IsInstanceHealthyAsync)));
	}

	/// <inheritdoc />
	protected override PapercutBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PapercutConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PapercutBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PapercutConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PapercutBuilder Merge(PapercutConfiguration oldValue, PapercutConfiguration newValue)
	{
		return new PapercutBuilder(new PapercutConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Determines whether the instance is healthy or not.
	/// </summary>
	/// <param name="response">The HTTP response that contains the health information.</param>
	/// <returns>A value indicating whether the instance is healthy or not.</returns>
	private static async Task<bool> IsInstanceHealthyAsync(HttpResponseMessage response)
	{
		var body = await response.Content.ReadAsStringAsync()
			.ConfigureAwait(false);

		return "Papercut WebUI server started successfully.".Equals(body, StringComparison.OrdinalIgnoreCase);
	}
}
