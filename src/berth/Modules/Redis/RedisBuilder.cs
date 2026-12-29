// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Redis;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class RedisBuilder : ContainerBuilder<RedisBuilder, RedisContainer, RedisConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort REDIS_PORT = 6379;

	/// <summary>
	/// Initializes a new instance of the <see cref="RedisBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>redis:7.0@sha256:352c1fdadc91926edda08f45aeb3f27f37194c2f14101229c0523a11195c96e3</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/redis/tags" />.
	/// <include file="RedisBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RedisBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RedisBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/redis/tags" />.
	/// <include file="RedisBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RedisBuilder(IImage image)
		: this(new RedisConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RedisBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private RedisBuilder(RedisConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override RedisConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override RedisContainer Build()
	{
		Validate();
		return new RedisContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override RedisBuilder Init()
	{
		return base.Init()
			.WithPortBinding(REDIS_PORT, true)
			.WithConnectionStringProvider(() => new RedisConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted("redis-cli", "ping"));
	}

	/// <inheritdoc />
	protected override RedisBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RedisConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RedisBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new RedisConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override RedisBuilder Merge(RedisConfiguration oldValue, RedisConfiguration newValue)
	{
		return new RedisBuilder(new RedisConfiguration(oldValue, newValue));
	}
}
