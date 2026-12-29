// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Ollama;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class OllamaBuilder : ContainerBuilder<OllamaBuilder, OllamaContainer, OllamaConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort OLLAMA_PORT = 11434;

	/// <summary>
	/// Initializes a new instance of the <see cref="OllamaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>ollama/ollama:0.6.6@sha256:d42df3fe2285ca1f9f3b6f90dce394d73d7dd024a63104f9a5056ce1da4db1be</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/ollama/ollama/tags" />.
	/// <include file="OllamaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public OllamaBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="OllamaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/ollama/ollama/tags" />.
	/// <include file="OllamaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public OllamaBuilder(IImage image)
		: this(new OllamaConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="OllamaBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private OllamaBuilder(OllamaConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override OllamaConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override OllamaContainer Build()
	{
		Validate();
		return new OllamaContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override OllamaBuilder Init()
	{
		return base.Init()
			.WithPortBinding(OLLAMA_PORT, true)
			.WithConnectionStringProvider(() => new OllamaConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/api/version").ForPort(OLLAMA_PORT)));
	}

	/// <inheritdoc />
	protected override OllamaBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new OllamaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override OllamaBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new OllamaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override OllamaBuilder Merge(OllamaConfiguration oldValue, OllamaConfiguration newValue)
	{
		return new OllamaBuilder(new OllamaConfiguration(oldValue, newValue));
	}
}
