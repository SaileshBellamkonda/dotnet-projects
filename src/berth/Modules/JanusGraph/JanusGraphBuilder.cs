// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.JanusGraph;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class JanusGraphBuilder : ContainerBuilder<JanusGraphBuilder, JanusGraphContainer, JanusGraphConfiguration>
{
	/// <summary>
	/// The port of the Gremlin server in the container.
	/// </summary>
	public const ushort JANUS_GRAPH_PORT = 8182;

	/// <summary>
	/// Initializes a new instance of the <see cref="JanusGraphBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>janusgraph/janusgraph:1.0.0@sha256:164893be6d2bb20d07729413fbae7e844d26ddbb2ebdad4cd3bad9187f464faa</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/janusgraph/janusgraph/tags" />.
	/// <include file="JanusGraphBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public JanusGraphBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JanusGraphBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/janusgraph/janusgraph/tags" />.
	/// <include file="JanusGraphBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public JanusGraphBuilder(IImage image)
		: this(new JanusGraphConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JanusGraphBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private JanusGraphBuilder(JanusGraphConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override JanusGraphConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override JanusGraphContainer Build()
	{
		Validate();
		return new JanusGraphContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override JanusGraphBuilder Init()
	{
		return base.Init()
			.WithPortBinding(JANUS_GRAPH_PORT, true)
			.WithEnvironment("janusgraph.storage.backend", "inmemory")
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Channel started at port"));
	}

	/// <inheritdoc />
	protected override JanusGraphBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new JanusGraphConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override JanusGraphBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new JanusGraphConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override JanusGraphBuilder Merge(JanusGraphConfiguration oldValue, JanusGraphConfiguration newValue)
	{
		return new JanusGraphBuilder(new JanusGraphConfiguration(oldValue, newValue));
	}
}
