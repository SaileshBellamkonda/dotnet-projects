// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Chroma;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ChromaBuilder : ContainerBuilder<ChromaBuilder, ChromaContainer, ChromaConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort CHROMA_PORT = 8000;

	/// <summary>
	/// Initializes a new instance of the <see cref="ChromaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>chromadb/chroma:1.5.9@sha256:1e0b73a187a28757c572acba508c46f48c9e8b0acaf5c20e6d95cdedce1acdf6</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/chromadb/chroma/tags" />.
	/// <include file="ChromaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ChromaBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ChromaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/chromadb/chroma/tags" />.
	/// <include file="ChromaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ChromaBuilder(IImage image)
		: this(new ChromaConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ChromaBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ChromaBuilder(ChromaConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ChromaConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override ChromaContainer Build()
	{
		Validate();
		return new ChromaContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ChromaBuilder Init()
	{
		return base.Init()
			.WithPortBinding(CHROMA_PORT, true)
			.WithConnectionStringProvider(() => new ChromaConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new WaitUntil()));
	}

	/// <inheritdoc />
	protected override ChromaBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ChromaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ChromaBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ChromaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ChromaBuilder Merge(ChromaConfiguration oldValue, ChromaConfiguration newValue)
	{
		return new ChromaBuilder(new ChromaConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Waits until the heartbeat endpoint responds successfully.
	/// </summary>
	/// <remarks>
	/// Uses the heartbeat endpoint to detect readiness of the Chroma container.
	/// Chroma 0.5.16 introduced the v2 API, and Chroma 1.0.0 removed the v1 API.
	/// The wait strategy checks the v2 heartbeat first and falls back to the v1
	/// heartbeat for versions prior to 0.5.16.
	/// </remarks>
	private sealed class WaitUntil : IWaitUntil
	{
		private static readonly HttpWaitStrategy WaitUntilV2HeartbeatIsSucceeded = new HttpWaitStrategy()
			.ForPath("/api/v2/heartbeat")
			.ForPort(CHROMA_PORT);

		private static readonly HttpWaitStrategy WaitUntilV1HeartbeatIsSucceeded = new HttpWaitStrategy()
			.ForPath("/api/v1/heartbeat")
			.ForPort(CHROMA_PORT);

		/// <inheritdoc />
		public async Task<bool> UntilAsync(IContainer container)
		{
			var v2HeartbeatSucceeded = await WaitUntilV2HeartbeatIsSucceeded.UntilAsync(container)
				.ConfigureAwait(false);

			if (v2HeartbeatSucceeded)
			{
				return true;
			}

			return await WaitUntilV1HeartbeatIsSucceeded.UntilAsync(container)
				.ConfigureAwait(false);
		}
	}
}
