// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Redpanda;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class RedpandaBuilder : ContainerBuilder<RedpandaBuilder, RedpandaContainer, RedpandaConfiguration>
{
	/// <summary>
	/// The port of the Kafka API for clients on the host.
	/// </summary>
	public const ushort REDPANDA_PORT = 9092;

	/// <summary>
	/// The port of the schema registry in the container.
	/// </summary>
	public const ushort SCHEMA_REGISTRY_PORT = 8081;

	/// <summary>
	/// The path of the startup script in the container.
	/// </summary>
	public const string STARTUP_SCRIPT_FILE_PATH = "/gb-berth.sh";

	/// <summary>
	/// Initializes a new instance of the <see cref="RedpandaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>docker.redpanda.com/redpandadata/redpanda:v22.2.1@sha256:37cb68aef0d8635de25bd078d20690e9d5f70fe02a92e2b95314c8effc59fc58</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/redpandadata/redpanda/tags" />.
	/// <include file="RedpandaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RedpandaBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RedpandaBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/redpandadata/redpanda/tags" />.
	/// <include file="RedpandaBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RedpandaBuilder(IImage image)
		: this(new RedpandaConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RedpandaBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private RedpandaBuilder(RedpandaConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override RedpandaConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override RedpandaContainer Build()
	{
		Validate();
		return new RedpandaContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override RedpandaBuilder Init()
	{
		return base.Init()
			.WithPortBinding(SCHEMA_REGISTRY_PORT, true)
			.WithPortBinding(REDPANDA_PORT, true)
			.WithConnectionStringProvider(() => new RedpandaConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Started Kafka API server"))
			.WithStartupScript(container =>
			{
				const char lf = '\n';
				var startupScript = new StringBuilder();
				startupScript.Append("#!/bin/bash");
				startupScript.Append(lf);
				startupScript.Append("/usr/bin/rpk redpanda start ");
				startupScript.Append("--mode dev-container ");
				startupScript.Append("--smp 1 ");
				startupScript.Append("--memory 1G ");
				startupScript.Append("--kafka-addr PLAINTEXT://0.0.0.0:29092,OUTSIDE://0.0.0.0:9092 ");
				startupScript.Append("--advertise-kafka-addr PLAINTEXT://127.0.0.1:29092,OUTSIDE://" + container.Hostname + ":" + container.GetMappedPublicPort(REDPANDA_PORT));
				return startupScript.ToString();
			});
	}

	/// <inheritdoc />
	protected override RedpandaBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RedpandaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RedpandaBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RedpandaConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RedpandaBuilder Merge(RedpandaConfiguration oldValue, RedpandaConfiguration newValue)
	{
		return new RedpandaBuilder(new RedpandaConfiguration(oldValue, newValue));
	}
}
