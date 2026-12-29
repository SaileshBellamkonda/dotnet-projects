// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.K3s;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class K3sBuilder : ContainerBuilder<K3sBuilder, K3sContainer, K3sConfiguration>
{
	/// <summary>
	/// The port of the Kubernetes API server in the container.
	/// </summary>
	public const ushort KUBE_SECURE_PORT = 6443;

	/// <summary>
	/// The port of the Rancher webhook in the container.
	/// </summary>
	public const ushort RANCHER_WEBHOOK_PORT = 8443;

	/// <summary>
	/// Initializes a new instance of the <see cref="K3sBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>rancher/k3s:v1.26.2-k3s1@sha256:a0a409f92f0d0a51b5688f055327035ad3bb8fba5ef73f698c5fb09481039804</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/rancher/k3s/tags" />.
	/// <include file="K3sBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public K3sBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="K3sBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/rancher/k3s/tags" />.
	/// <include file="K3sBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public K3sBuilder(IImage image)
		: this(new K3sConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="K3sBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private K3sBuilder(K3sConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override K3sConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override K3sContainer Build()
	{
		Validate();
		return new K3sContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override K3sBuilder Init()
	{
		return base.Init()
			.WithPrivileged(true)
			.WithPortBinding(KUBE_SECURE_PORT, true)
			.WithPortBinding(RANCHER_WEBHOOK_PORT, true)
			.WithBindMount("/sys/fs/cgroup", "/sys/fs/cgroup", AccessMode.ReadWrite)
			.WithTmpfsMount("/run")
			.WithTmpfsMount("/var/run")
			.WithCommand("server", "--disable=traefik")
			.WithCreateParameterModifier(parameterModifier => parameterModifier.HostConfig.CgroupnsMode = "host")
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Node controller sync successful"));
	}

	/// <inheritdoc />
	protected override K3sBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new K3sConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override K3sBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new K3sConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override K3sBuilder Merge(K3sConfiguration oldValue, K3sConfiguration newValue)
	{
		return new K3sBuilder(new K3sConfiguration(oldValue, newValue));
	}
}
