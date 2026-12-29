// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Cassandra;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class CassandraBuilder : ContainerBuilder<CassandraBuilder, CassandraContainer, CassandraConfiguration>
{
	/// <summary>
	/// The port of the CQL native transport in the container.
	/// </summary>
	public const ushort CQL_PORT = 9042;

	/// <summary>
	/// The name of the datacenter of the node.
	/// </summary>
	public const string DEFAULT_DATACENTER_NAME = "dc1";

	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>cassandra:5.0@sha256:f65a731d1f9cb554205ef5af05ee62b7607076b4b63e4606f52319e84b53db6f</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/cassandra/tags" />.
	/// <include file="CassandraBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CassandraBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/cassandra/tags" />.
	/// <include file="CassandraBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CassandraBuilder(IImage image)
		: this(new CassandraConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private CassandraBuilder(CassandraConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override CassandraConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override CassandraContainer Build()
	{
		Validate();
		return new CassandraContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override CassandraBuilder Init()
	{
		return base.Init()
			.WithPortBinding(CQL_PORT, true)
			.WithEnvironment("JVM_OPTS", "-Dcassandra.skip_wait_for_gossip_to_settle=0 -Dcassandra.initial_token=0")
			.WithEnvironment("HEAP_NEWSIZE", "128M")
			.WithEnvironment("MAX_HEAP_SIZE", "1024M")
			.WithEnvironment("CASSANDRA_SNITCH", "GossipingPropertyFileSnitch")
			.WithEnvironment("CASSANDRA_ENDPOINT_SNITCH", "GossipingPropertyFileSnitch")
			.WithEnvironment("CASSANDRA_DC", DEFAULT_DATACENTER_NAME)
			.WithConnectionStringProvider(() => new CassandraConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Startup complete"));
	}

	/// <inheritdoc />
	protected override CassandraBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CassandraConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CassandraBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CassandraConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CassandraBuilder Merge(CassandraConfiguration oldValue, CassandraConfiguration newValue)
	{
		return new CassandraBuilder(new CassandraConfiguration(oldValue, newValue));
	}
}
