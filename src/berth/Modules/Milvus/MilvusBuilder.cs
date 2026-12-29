// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Milvus;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class MilvusBuilder : ContainerBuilder<MilvusBuilder, MilvusContainer, MilvusConfiguration>
{
	/// <summary>
	/// The path in the container of the configuration of the embedded etcd.
	/// </summary>
	public const string MILVUS_ETCD_CONFIG_FILE_PATH = "/milvus/configs/embedEtcd.yaml";

	/// <summary>
	/// The port that the server listens on for management requests in the container.
	/// </summary>
	public const ushort MILVUS_MANAGEMENT_PORT = 9091;

	/// <summary>
	/// The port that the server listens on for gRPC requests in the container.
	/// </summary>
	public const ushort MILVUS_GRPC_PORT = 19530;

	private static readonly byte[] EtcdConfig = Encoding.Default.GetBytes(string.Join("\n", "advertise-client-urls: http://0.0.0.0:2379", "listen-client-urls: http://0.0.0.0:2379"));

	/// <summary>
	/// Initializes a new instance of the <see cref="MilvusBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>milvusdb/milvus:v2.3.10@sha256:cf484d4ed5a29d4f33664152a0793aeff6b19a03da8f7ce07a9a4834ce2ed2dd</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/milvusdb/milvus/tags" />.
	/// <include file="MilvusBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MilvusBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MilvusBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/milvusdb/milvus/tags" />.
	/// <include file="MilvusBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MilvusBuilder(IImage image)
		: this(new MilvusConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MilvusBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private MilvusBuilder(MilvusConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override MilvusConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the etcd endpoint.
	/// </summary>
	/// <param name="etcdEndpoint">The etcd endpoint.</param>
	/// <returns>A configured instance of <see cref="MilvusBuilder" />.</returns>
	public MilvusBuilder WithEtcdEndpoint(string etcdEndpoint)
	{
		return WithEnvironment("ETCD_USE_EMBED", "false")
			.WithEnvironment("ETCD_CONFIG_PATH", string.Empty)
			.WithEnvironment("ETCD_DATA_DIR", string.Empty)
			.WithEnvironment("ETCD_ENDPOINTS", etcdEndpoint);
	}

	/// <inheritdoc />
	public override MilvusContainer Build()
	{
		Validate();
		return new MilvusContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override MilvusBuilder Init()
	{
		return base.Init()
			.WithPortBinding(MILVUS_MANAGEMENT_PORT, true)
			.WithPortBinding(MILVUS_GRPC_PORT, true)
			.WithCommand("milvus", "run", "standalone")
			.WithEnvironment("DEPLOY_MODE", "STANDALONE")
			.WithEnvironment("COMMON_STORAGETYPE", "local")
			// For embedded etcd only; see WithEtcdEndpoint(string) for using an external etcd.
			.WithEnvironment("ETCD_USE_EMBED", "true")
			.WithEnvironment("ETCD_CONFIG_PATH", MILVUS_ETCD_CONFIG_FILE_PATH)
			.WithEnvironment("ETCD_DATA_DIR", "/var/lib/milvus/etcd")
			.WithResourceMapping(EtcdConfig, FilePath.Of(MILVUS_ETCD_CONFIG_FILE_PATH))
			.WithConnectionStringProvider(() => new MilvusConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilContainerIsHealthy())
			.WithCreateParameterModifier(parameterModifier =>
				parameterModifier.Healthcheck = Healthcheck.Instance);
	}

	/// <inheritdoc />
	protected override MilvusBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MilvusConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MilvusBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MilvusConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MilvusBuilder Merge(MilvusConfiguration oldValue, MilvusConfiguration newValue)
	{
		return new MilvusBuilder(new MilvusConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// This setup mirrors the behavior of Milvus's official configuration:
	/// https://github.com/milvus-io/milvus/blob/4def0255a928287f982f1d6b8c53ed32127bb84d/scripts/standalone_embed.sh#L56-L60
	/// </summary>
	private sealed class Healthcheck : HealthcheckConfig
	{
		private Healthcheck()
		{
			Test = ["CMD-SHELL", $"curl -f http://localhost:{MILVUS_MANAGEMENT_PORT}/healthz"];
			Interval = TimeSpan.FromSeconds(30);
			Timeout = TimeSpan.FromSeconds(20);
			StartPeriod = TimeSpan.FromSeconds(90);
			Retries = 3;
		}

		/// <summary>
		/// Gets the <see cref="HealthcheckConfig" /> instance.
		/// </summary>
		public static HealthcheckConfig Instance { get; }
			= new Healthcheck();
	}
}
