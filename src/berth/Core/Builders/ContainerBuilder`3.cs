// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders;

/// <summary>
/// An abstract fluent Docker container builder.
/// </summary>
/// <typeparam name="TBuilderEntity">The builder entity.</typeparam>
/// <typeparam name="TContainerEntity">The resource entity.</typeparam>
/// <typeparam name="TConfigurationEntity">The configuration entity.</typeparam>
/// <remarks>
/// Initializes a new instance of the <see cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" /> class.
/// </remarks>
/// <param name="dockerResourceConfiguration">The Docker resource configuration.</param>
[PublicAPI]
public abstract class ContainerBuilder<TBuilderEntity, TContainerEntity, TConfigurationEntity>(TConfigurationEntity dockerResourceConfiguration) : AbstractBuilder<TBuilderEntity, TContainerEntity, CreateContainerParameters, TConfigurationEntity>(dockerResourceConfiguration), IContainerBuilder<TBuilderEntity, TContainerEntity, TConfigurationEntity>
	where TBuilderEntity : ContainerBuilder<TBuilderEntity, TContainerEntity, TConfigurationEntity>
	where TContainerEntity : IContainer
	where TConfigurationEntity : IContainerConfiguration
{
	/// <summary>
	/// Gets the name of the environment variable that must be set to accept the image license agreement.
	/// </summary>
	protected virtual string? AcceptLicenseAgreementEnvVar { get; }

	/// <summary>
	/// Gets the expected value of <see cref="AcceptLicenseAgreementEnvVar" /> that indicates acceptance of the license agreement.
	/// </summary>
	protected virtual string? AcceptLicenseAgreement { get; }

	/// <summary>
	/// Gets the expected value of <see cref="AcceptLicenseAgreementEnvVar" /> that indicates rejection of the license agreement.
	/// </summary>
	protected virtual string? DeclineLicenseAgreement { get; }

	/// <inheritdoc />
	public virtual TBuilderEntity WithAcceptLicenseAgreement(bool acceptLicenseAgreement)
	{
		const string licenseAgreementNotRequired = "The module does not require you to accept a license agreement.";
		throw new InvalidOperationException(licenseAgreementNotRequired);
	}

	/// <inheritdoc />
	public virtual TBuilderEntity WithSsl(string certificateFilePath, string certificateKeyFilePath) => WithSsl(FilePath.Of(certificateFilePath), FilePath.Of(certificateKeyFilePath));

	/// <inheritdoc />
	public virtual TBuilderEntity WithSsl(FilePath certificateFilePath, FilePath certificateKeyFilePath)
	{
		const string sslNotSupported = "The module does not support SSL.";
		throw new InvalidOperationException(sslNotSupported);
	}

	/// <inheritdoc />
	public TBuilderEntity DependsOn(IContainer container)
	{
		IContainer[] containers = [container];
		return Clone(new ContainerConfiguration(containers: containers));
	}

	/// <inheritdoc />
	public TBuilderEntity DependsOn(INetwork network) => WithNetwork(network);

	/// <inheritdoc />
	public TBuilderEntity DependsOn(IVolume volume, string destination) => WithVolumeMount(volume, destination);

	/// <inheritdoc />
	public TBuilderEntity DependsOn(IVolume volume, string destination, AccessMode accessMode) => WithVolumeMount(volume, destination, accessMode);

	/// <inheritdoc />
	public TBuilderEntity WithImage(string image) => WithImage(new DockerImage(image));

	/// <inheritdoc />
	public TBuilderEntity WithImage(IImage image) => Clone(new ContainerConfiguration(image: image.ApplyImageNameSubstitution()));

	/// <inheritdoc />
	public TBuilderEntity WithImagePullPolicy(Func<ImageInspectResponse?, bool> imagePullPolicy) => Clone(new ContainerConfiguration(imagePullPolicy: imagePullPolicy));

	/// <inheritdoc />
	public TBuilderEntity WithName(string name) => Clone(new ContainerConfiguration(name: name));

	/// <inheritdoc />
	public TBuilderEntity WithHostname(string hostname) => Clone(new ContainerConfiguration(hostname: hostname));

	/// <inheritdoc />
	public TBuilderEntity WithMacAddress(string macAddress) => Clone(new ContainerConfiguration(macAddress: macAddress));

	/// <inheritdoc />
	public TBuilderEntity WithWorkingDirectory(string workingDirectory) => Clone(new ContainerConfiguration(workingDirectory: workingDirectory));

	/// <inheritdoc />
	public TBuilderEntity WithEntrypoint(params string[] entrypoint) => Clone(new ContainerConfiguration(entrypoint: entrypoint));

	/// <inheritdoc />
	public TBuilderEntity WithCommand(params string[] command)
	{
		var composable = new AppendEnumerable<string>(command);
		return WithCommand(composable);
	}

	/// <inheritdoc />
	public TBuilderEntity WithCommand(ComposableEnumerable<string> command) => Clone(new ContainerConfiguration(command: command));

	/// <inheritdoc />
	public TBuilderEntity WithEnvironment(string name, string value)
	{
		var environments = new Dictionary<string, string> { { name, value } };
		return Clone(new ContainerConfiguration(environments: environments));
	}

	/// <inheritdoc />
	public TBuilderEntity WithEnvironment(IReadOnlyDictionary<string, string> environments) => Clone(new ContainerConfiguration(environments: environments));

	/// <inheritdoc />
	public TBuilderEntity WithExposedPort(int port) => WithExposedPort(port.ToString(CultureInfo.InvariantCulture));

	/// <inheritdoc />
	public TBuilderEntity WithExposedPort(string port)
	{
		var exposedPorts = new Dictionary<string, string> { { port, port } };
		return Clone(new ContainerConfiguration(exposedPorts: exposedPorts));
	}

	/// <inheritdoc />
	public TBuilderEntity WithPortBinding(int port, bool assignRandomHostPort = false) => WithPortBinding(port.ToString(CultureInfo.InvariantCulture), assignRandomHostPort);

	/// <inheritdoc />
	public TBuilderEntity WithPortBinding(int hostPort, int containerPort) => WithPortBinding(hostPort.ToString(CultureInfo.InvariantCulture), containerPort.ToString(CultureInfo.InvariantCulture));

	/// <inheritdoc />
	public TBuilderEntity WithPortBinding(string port, bool assignRandomHostPort = false)
	{
		// Use an empty string instead of "0": https://github.com/docker/for-mac/issues/5588#issuecomment-934600089.
		string hostPort = assignRandomHostPort ? string.Empty : port;
		return WithPortBinding(hostPort, port);
	}

	/// <inheritdoc />
	public TBuilderEntity WithPortBinding(string hostPort, string containerPort)
	{
		// Remove this together with BerthSettings.CleanupPublicHostPort.
		hostPort = "0".Equals(hostPort, StringComparison.OrdinalIgnoreCase) ? string.Empty : hostPort;

		var portBindings = new Dictionary<string, string> { { containerPort, hostPort } };
		return Clone(new ContainerConfiguration(portBindings: portBindings)).WithExposedPort(containerPort);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(IResourceMapping resourceMapping)
	{
		IResourceMapping[] resourceMappings = [resourceMapping];
		return Clone(new ContainerConfiguration(resourceMappings: resourceMappings));
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(byte[] resourceContent, FileInfo target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(target);

		return WithResourceMapping(resourceContent, FilePath.Of(target.ToString()), uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(byte[] resourceContent, FilePath target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644) => WithResourceMapping(new BinaryResourceMapping(resourceContent, target.Value, uid, gid, fileMode));

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(DirectoryInfo source, DirectoryInfo target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		return WithResourceMapping(DirectoryPath.Of(source.FullName), DirectoryPath.Of(target.ToString()), uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(DirectoryPath source, DirectoryPath target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644) => WithResourceMapping(new FileResourceMapping(source.Value, target.Value, uid, gid, fileMode));

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(FileInfo source, DirectoryInfo target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		return WithResourceMapping(FilePath.Of(source.FullName), DirectoryPath.Of(target.ToString()), uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(FilePath source, DirectoryPath target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		string fileName = Path.GetFileName(source.Value);
		var filePath = FilePath.Of(Path.Combine(target.Value, fileName));
		return WithResourceMapping(source, filePath, uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(FileInfo source, FileInfo target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		return WithResourceMapping(FilePath.Of(source.FullName), FilePath.Of(target.ToString()), uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(FilePath source, FilePath target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		using FileStream fileStream = new FileInfo(source.Value).Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using var streamReader = new BinaryReader(fileStream);
		byte[] resourceContent = streamReader.ReadBytes((int)streamReader.BaseStream.Length);
		return WithResourceMapping(resourceContent, target, uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(Uri source, DirectoryInfo target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(target);

		return WithResourceMapping(source, DirectoryPath.Of(target.ToString()), uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(Uri source, DirectoryPath target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(source);

		const string message = "The URI '{0}' does not contain a file name segment.";

		string fileName = Path.GetFileName(source.LocalPath);

		_ = Guard.Argument(source, nameof(source))
			.ThrowIf(_ => string.IsNullOrEmpty(fileName), argument => new ArgumentException(string.Format(CultureInfo.CurrentCulture, message, argument.Value), argument.Name));

		var filePath = FilePath.Of(Path.Combine(target.Value, fileName));
		return WithResourceMapping(source, filePath, uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(Uri source, FileInfo target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(target);

		return WithResourceMapping(source, FilePath.Of(target.ToString()), uid, gid, fileMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithResourceMapping(Uri source, FilePath target, uint uid = 0, uint gid = 0, UnixFileModes fileMode = Unix.FILE_MODE644)
	{
		ArgumentNullException.ThrowIfNull(source);

		if (source.IsFile)
		{
			return WithResourceMapping(FilePath.Of(source.LocalPath), target, uid, gid, fileMode);
		}
		else
		{
			return WithResourceMapping(new UriResourceMapping(source, target.Value, uid, gid, fileMode));
		}
	}

	/// <inheritdoc />
	public TBuilderEntity WithMount(IMount mount)
	{
		IMount[] mounts = [mount];
		return Clone(new ContainerConfiguration(mounts: mounts));
	}

	/// <inheritdoc />
	public TBuilderEntity WithBindMount(string source, string destination) => WithBindMount(source, destination, AccessMode.ReadWrite);

	/// <inheritdoc />
	public TBuilderEntity WithBindMount(string source, string destination, AccessMode accessMode) => WithMount(new BindMount(source, destination, accessMode));

	/// <inheritdoc />
	public TBuilderEntity WithVolumeMount(string source, string destination) => WithVolumeMount(source, destination, AccessMode.ReadWrite);

	/// <inheritdoc />
	public TBuilderEntity WithVolumeMount(string source, string destination, AccessMode accessMode)
	{
		IVolume volume = new FromExistingVolume().WithName(source).Build();
		return WithVolumeMount(volume, destination, accessMode);
	}

	/// <inheritdoc />
	public TBuilderEntity WithVolumeMount(IVolume volume, string destination) => WithVolumeMount(volume, destination, AccessMode.ReadWrite);

	/// <inheritdoc />
	public TBuilderEntity WithVolumeMount(IVolume volume, string destination, AccessMode accessMode) => WithMount(new VolumeMount(volume, destination, accessMode));

	/// <inheritdoc />
	public TBuilderEntity WithTmpfsMount(string destination) => WithTmpfsMount(destination, AccessMode.ReadWrite);

	/// <inheritdoc />
	public TBuilderEntity WithTmpfsMount(string destination, AccessMode accessMode) => WithMount(new TmpfsMount(destination, accessMode));

	/// <inheritdoc />
	public TBuilderEntity WithNetwork(string name)
	{
		INetwork network = new FromExistingNetwork().WithName(name).Build();
		return WithNetwork(network);
	}

	/// <inheritdoc />
	public TBuilderEntity WithNetwork(INetwork network)
	{
		INetwork[] networks = [network];
		return Clone(new ContainerConfiguration(networks: networks));
	}

	/// <inheritdoc />
	public TBuilderEntity WithNetworkAliases(params string[] networkAliases) => WithNetworkAliases(networkAliases.AsEnumerable());

	/// <inheritdoc />
	public TBuilderEntity WithNetworkAliases(IEnumerable<string> networkAliases) => Clone(new ContainerConfiguration(networkAliases: networkAliases));

	/// <inheritdoc />
	public TBuilderEntity WithExtraHost(string hostname, string ipAddress)
	{
		string[] extraHosts = new[] { string.Join(":", hostname, ipAddress) };
		return Clone(new ContainerConfiguration(extraHosts: extraHosts));
	}

	/// <inheritdoc />
	public TBuilderEntity WithAutoRemove(bool autoRemove) => Clone(new ContainerConfiguration(autoRemove: autoRemove));

	/// <inheritdoc />
	public TBuilderEntity WithPrivileged(bool privileged) => Clone(new ContainerConfiguration(privileged: privileged));

	/// <inheritdoc />
	public TBuilderEntity WithPauseSupport() => Clone(new ContainerConfiguration(pauseSupport: true));

	/// <inheritdoc />
	public TBuilderEntity WithOutputConsumer(IOutputConsumer outputConsumer) => Clone(new ContainerConfiguration(outputConsumer: outputConsumer));

	/// <inheritdoc />
	public TBuilderEntity WithWaitStrategy(IWaitForContainerOS waitStrategy)
	{
		ArgumentNullException.ThrowIfNull(waitStrategy);

		return Clone(new ContainerConfiguration(waitStrategies: waitStrategy.Build()));
	}

	/// <inheritdoc />
	public TBuilderEntity WithStartupCallback(Func<TContainerEntity, CancellationToken, Task> startupCallback) => Clone(new ContainerConfiguration(startupCallback: (container, _, ct) => startupCallback((TContainerEntity)container, ct)));

	/// <inheritdoc />
	public TBuilderEntity WithStartupCallback(Func<TContainerEntity, TConfigurationEntity, CancellationToken, Task> startupCallback) => Clone(new ContainerConfiguration(startupCallback: (container, configuration, ct) => startupCallback((TContainerEntity)container, (TConfigurationEntity)configuration, ct)));

	/// <inheritdoc />
	public TBuilderEntity WithConnectionStringProvider(IConnectionStringProviderFactory<TContainerEntity, TConfigurationEntity> connectionStringProviderFactory) => Clone(new ContainerConfiguration(connectionStringProviderFactory: connectionStringProviderFactory.Create));

	/// <inheritdoc />
	public TBuilderEntity WithConnectionStringProvider(Func<IConnectionStringProvider<TContainerEntity, TConfigurationEntity>> connectionStringProviderFactory) => WithConnectionStringProvider(new ConnectionStringProviderFactory<TContainerEntity, TConfigurationEntity>(connectionStringProviderFactory));

	/// <summary>
	/// Creates a network for a container of this builder, on the engine that this builder names.
	/// </summary>
	/// <remarks>
	/// A module calls this in <see cref="AbstractBuilder{TBuilderEntity, TResourceEntity, TCreateResourceEntity, TConfigurationEntity}.Build" />,
	/// when the configuration is complete. The network takes the runtime, the logger and the cleanup setting of this builder.
	/// </remarks>
	/// <returns>The network, which is not created yet.</returns>
	protected INetwork CreateSidecarNetwork() => WithSettingsOfThisBuilder(new NetworkBuilder()).Build();

	/// <summary>
	/// Configures the builder of a container that a module runs beside its own, so that both run on the same engine.
	/// </summary>
	/// <remarks>
	/// A module calls this in <see cref="AbstractBuilder{TBuilderEntity, TResourceEntity, TCreateResourceEntity, TConfigurationEntity}.Build" />,
	/// when the configuration is complete. The sidecar takes the runtime, the logger and the cleanup setting of this
	/// builder. It takes pause support when this builder declares it, or when the container of this builder needs another
	/// engine than <c>wslc</c> for another reason. Labels, parameter modifiers, the image pull policy and reuse stay with
	/// the container of this builder.
	/// </remarks>
	/// <typeparam name="TSidecarBuilder">The type of the sidecar builder.</typeparam>
	/// <typeparam name="TSidecarContainer">The type of the sidecar container.</typeparam>
	/// <typeparam name="TSidecarConfiguration">The type of the sidecar configuration.</typeparam>
	/// <param name="sidecar">The builder of the sidecar.</param>
	/// <returns>The configured builder.</returns>
	protected TSidecarBuilder ConfigureSidecar<TSidecarBuilder, TSidecarContainer, TSidecarConfiguration>(IContainerBuilder<TSidecarBuilder, TSidecarContainer, TSidecarConfiguration> sidecar)
		where TSidecarBuilder : IContainerBuilder<TSidecarBuilder, TSidecarContainer, TSidecarConfiguration>
		where TSidecarContainer : IContainer
		where TSidecarConfiguration : IContainerConfiguration
	{
		ArgumentNullException.ThrowIfNull(sidecar);

		TSidecarBuilder configured = WithSettingsOfThisBuilder(sidecar);
		return NeedsPauseSupportOnSidecar() ? configured.WithPauseSupport() : configured;
	}

	/// <inheritdoc />
	protected override TBuilderEntity Init() => base.Init().WithImagePullPolicy(PullPolicy.Missing).WithPortForwarding().WithOutputConsumer(Consume.DoNotConsumeStdoutAndStderr()).WithWaitStrategy(Wait.ForUnixContainer()).WithStartupCallback((_, _, _) => Task.CompletedTask);

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		const string reuseNotSupported = "Reuse cannot be used in conjunction with WithAutoRemove(true).";
		_ = Guard.Argument(DockerResourceConfiguration, nameof(DockerResourceConfiguration.Reuse))
			.ThrowIf(argument => argument.Value.Reuse == true && argument.Value.AutoRemove.HasValue && argument.Value.AutoRemove.Value, argument => new ArgumentException(reuseNotSupported, argument.Name));

		_ = Guard.Argument(DockerResourceConfiguration.Image, nameof(DockerResourceConfiguration.Image))
			.NotNull();
	}

	/// <summary>
	/// Validates the license agreement.
	/// </summary>
	/// <exception cref="ArgumentException">Thrown when the license agreement is not accepted.</exception>
	protected virtual void ValidateLicenseAgreement()
	{
		const string message = "The image '{0}' requires you to accept a license agreement.";

		// Only a module that sets both properties calls this method.
		bool licenseAgreementNotAccepted(TConfigurationEntity value) =>
			!value.Environments.TryGetValue(AcceptLicenseAgreementEnvVar!, out string? licenseAgreementValue) || !AcceptLicenseAgreement!.Equals(licenseAgreementValue, StringComparison.Ordinal);

		_ = Guard.Argument(DockerResourceConfiguration, nameof(DockerResourceConfiguration.Image))
			.ThrowIf(argument => licenseAgreementNotAccepted(argument.Value), argument => new ArgumentException(string.Format(CultureInfo.CurrentCulture, message, argument.Value.Image.FullName), argument.Name));
	}

	/// <summary>
	/// Sets the startup script that the container runs as its main process.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The startup script is copied each time the container starts.
	/// The container runs it once the script has been copied completely.
	/// </para>
	/// <para>
	/// This method sets the startup callback, as does
	/// <see cref="WithStartupCallback(Func{TContainerEntity, CancellationToken, Task})" />.
	/// Whichever is called last replaces the other's callback.
	/// </para>
	/// </remarks>
	/// <param name="startupScript">The function that creates the startup script.</param>
	/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
	protected TBuilderEntity WithStartupScript(Func<TContainerEntity, string> startupScript)
	{
		const string startupScriptFilePath = "/gb-berth.sh";

		// The container empties the ready file before it runs the startup script.
		// After a restart, it waits until the ready file is copied again.
		const string startupReadyFilePath = "/gb-berth.ready";

		// exec lets the startup script receive the container's stop signal.
		const string startupCommand = "while [ ! -s " + startupReadyFilePath + " ]; do sleep 0.1; done; true > " + startupReadyFilePath + "; exec " + startupScriptFilePath;

		return WithEntrypoint("/bin/sh", "-c")
			.WithCommand(new OverwriteEnumerable<string>(new[] { startupCommand }))
			.WithStartupCallback(async (container, ct) =>
			{
				await container.CopyAsync(Encoding.Default.GetBytes(startupScript(container)), startupScriptFilePath, fileMode: Unix.FILE_MODE755, ct: ct)
					.ConfigureAwait(false);

				await container.CopyAsync([1], startupReadyFilePath, fileMode: Unix.FILE_MODE666, ct: ct)
					.ConfigureAwait(false);
			});
	}

	/// <summary>
	/// Clones the Docker resource builder configuration.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
	protected abstract TBuilderEntity Clone(IContainerConfiguration resourceConfiguration);

	private TBuilder WithSettingsOfThisBuilder<TBuilder, TResource, TCreateResource>(IAbstractBuilder<TBuilder, TResource, TCreateResource> builder)
		where TBuilder : IAbstractBuilder<TBuilder, TResource, TCreateResource>
	{
		TConfigurationEntity configuration = DockerResourceConfiguration;
		TBuilder configured = builder.WithLogger(configuration.Logger);

		if (configuration.Runtime != null)
		{
			configured = configured.WithRuntime(configuration.Runtime);
		}

		// A reused container has no session. What a module runs beside it keeps the default one, or nothing would remove it.
		return configuration.Reuse == true
			? configured
			: configured.WithLabel(ResourceCleanup.CLEANUP_SESSION_LABEL, configuration.SessionId.ToString("D"));
	}

	// Pause support only chooses the engine, so it also carries the other reasons that move a container from wslc.
	private bool NeedsPauseSupportOnSidecar()
	{
		TConfigurationEntity configuration = DockerResourceConfiguration;

		if (configuration.PauseSupport == true)
		{
			return true;
		}

		if (RuntimeProvider.Get(configuration.Runtime).Name != WslcRuntime.RUNTIME_NAME)
		{
			return false;
		}

		CreateContainerParameters parameters = DockerContainerOperations.GetCreateParameters(configuration, includeEngineResources: false);
		return RuntimeRouting.GetReasons(parameters, pauseSupport: false).Count > 0;
	}

	private TBuilderEntity WithPortForwarding()
	{
		const string hostname = "host.gb-berth.internal";
		return PortForwardingContainer.Instance != null && ContainerStates.Running.Equals(PortForwardingContainer.Instance.State) ? WithExtraHost(hostname, PortForwardingContainer.Instance.IpAddress) : Clone(new ContainerConfiguration());
	}

	/// <inheritdoc cref="NetworkBuilder" />
	private sealed class FromExistingNetwork : NetworkBuilder
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="FromExistingNetwork" /> class.
		/// </summary>
		public FromExistingNetwork()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FromExistingNetwork" /> class.
		/// </summary>
		/// <param name="dockerResourceConfiguration">The Docker resource configuration.</param>
		public FromExistingNetwork(INetworkConfiguration dockerResourceConfiguration)
			: base(dockerResourceConfiguration)
		{
		}

		/// <inheritdoc />
		public override INetwork Build() => new DockerNetwork(DockerResourceConfiguration.Name);

		/// <inheritdoc />
		protected override NetworkBuilder Merge(INetworkConfiguration oldValue, INetworkConfiguration newValue) => new FromExistingNetwork(new NetworkConfiguration(oldValue, newValue));

		/// <inheritdoc cref="INetwork" />
		/// <summary>
		/// Initializes a new instance of the <see cref="DockerNetwork" /> class.
		/// </summary>
		/// <param name="name">The name.</param>
		private sealed class DockerNetwork(string name) : INetwork
		{
			/// <inheritdoc />
			public string Name { get; } = name;

			/// <inheritdoc />
			public Task CreateAsync(CancellationToken ct = default) => Task.CompletedTask;

			/// <inheritdoc />
			public Task DeleteAsync(CancellationToken ct = default) => Task.CompletedTask;

			/// <inheritdoc />
			public ValueTask DisposeAsync() => default;
		}
	}

	/// <inheritdoc cref="VolumeBuilder" />
	private sealed class FromExistingVolume : VolumeBuilder
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="FromExistingVolume" /> class.
		/// </summary>
		public FromExistingVolume()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FromExistingVolume" /> class.
		/// </summary>
		/// <param name="dockerResourceConfiguration">The Docker resource configuration.</param>
		public FromExistingVolume(IVolumeConfiguration dockerResourceConfiguration)
			: base(dockerResourceConfiguration)
		{
		}

		/// <inheritdoc />
		public override IVolume Build() => new DockerVolume(DockerResourceConfiguration.Name);

		/// <inheritdoc />
		protected override VolumeBuilder Merge(IVolumeConfiguration oldValue, IVolumeConfiguration newValue) => new FromExistingVolume(new VolumeConfiguration(oldValue, newValue));

		/// <inheritdoc cref="IVolume" />
		/// <summary>
		/// Initializes a new instance of the <see cref="DockerVolume" /> class.
		/// </summary>
		/// <param name="name">The name.</param>
		private sealed class DockerVolume(string name) : IVolume
		{
			/// <inheritdoc />
			public string Name { get; } = name;

			/// <inheritdoc />
			public Task CreateAsync(CancellationToken ct = default) => Task.CompletedTask;

			/// <inheritdoc />
			public Task DeleteAsync(CancellationToken ct = default) => Task.CompletedTask;

			public ValueTask DisposeAsync() => default;
		}
	}
}
