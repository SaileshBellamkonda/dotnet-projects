// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using GoldBull.Berth.Networking;

namespace GoldBull.Berth.Containers;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
internal sealed class PortForwardingContainer : DockerContainer
{
	private readonly PortForwardingConfiguration _configuration;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The one instance forwards ports until the process ends.")]
	private SshForwardingSession? _session;

	static PortForwardingContainer()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PortForwardingContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	private PortForwardingContainer(PortForwardingConfiguration configuration)
		: base(configuration)
	{
		_configuration = configuration;
	}

	/// <summary>
	/// Gets the <see cref="PortForwardingContainer" /> instance.
	/// </summary>
	public static PortForwardingContainer? Instance { get; }
		= new PortForwardingBuilder().Build();

	/// <inheritdoc />
	/// <remarks>The containers that reach it get an extra host, so it has to be on the engine they move to.</remarks>
	private protected override string? RoutingReason => "host port forwarding";

	/// <summary>
	/// Exposes the host ports using SSH port forwarding.
	/// </summary>
	/// <param name="ports">The host ports to forward.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>A task that completes when the host ports are forwarded.</returns>
	/// <remarks>
	/// Skips host ports that are already forwarded. The port forwarding stays
	/// active until the test process exits.
	/// </remarks>
	public async Task ExposeHostPortsAsync(IEnumerable<ushort> ports, CancellationToken ct = default)
	{
		using IDisposable disposable = await AcquireLockAsync(ct)
			.ConfigureAwait(false);

		if (_session?.IsConnected != true)
		{
			if (_session != null)
			{
				await _session.DisposeAsync()
					.ConfigureAwait(false);
			}

			_session = await SshForwardingSession.ConnectAsync(Hostname, GetMappedPublicPort(PortForwardingBuilder.SSHD_PORT), _configuration.Username!, _configuration.Password!, ct) // The builder sets both.
				.ConfigureAwait(false);
		}

		foreach (ushort port in ports.Except([.. _session.ForwardedPorts]))
		{
			await _session.ForwardAsync(IPAddress.Loopback, port, port, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
	[PublicAPI]
	private sealed class PortForwardingBuilder : ContainerBuilder<PortForwardingBuilder, PortForwardingContainer, PortForwardingConfiguration>
	{
		public const string SSHD_IMAGE = StandInCommands.SSH_IMAGE;

		public const ushort SSHD_PORT = 22;

		/// <summary>
		/// Initializes a new instance of the <see cref="PortForwardingConfiguration" /> class.
		/// </summary>
		public PortForwardingBuilder()
			: this(new PortForwardingConfiguration())
		{
			DockerResourceConfiguration = Init().DockerResourceConfiguration;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="PortForwardingBuilder" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		private PortForwardingBuilder(PortForwardingConfiguration resourceConfiguration)
		{
			DockerResourceConfiguration = resourceConfiguration;
		}

		/// <inheritdoc />
		protected override PortForwardingConfiguration DockerResourceConfiguration { get; }

		/// <inheritdoc />
		public override PortForwardingContainer Build() =>
			// The port forwarding container only works in conjunction with the Docker host
			// auto-discovery. It does not support configuring individual Docker hosts. If
			// Berth cannot detect a Docker host configuration, do not create an
			// instance of the port forwarding container. To improve the user experience, it
			// is preferable to stop supporting `WithRuntime(string)` and instead rely
			// on the environment variables or the properties file custom configurations.
			// The base declares a container; without a runtime there is none, and Instance is null.
			RuntimeProvider.GetUnavailableReason(DockerResourceConfiguration.Runtime) != null ? null! : new PortForwardingContainer(DockerResourceConfiguration);

		/// <inheritdoc />
		protected override PortForwardingBuilder Init() => base.Init()
				.WithImage(SSHD_IMAGE)
				.WithPortBinding(SSHD_PORT, true)
				.WithUsername("root")
				.WithPassword("root")
				.WithWaitStrategy(Wait.ForUnixContainer()
					.UntilInternalTcpPortIsAvailable(SSHD_PORT)
					.UntilExternalTcpPortIsAvailable(SSHD_PORT));

		/// <inheritdoc />
		protected override PortForwardingBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration) => Merge(DockerResourceConfiguration, new PortForwardingConfiguration(resourceConfiguration));

		/// <inheritdoc />
		protected override PortForwardingBuilder Clone(IContainerConfiguration resourceConfiguration) => Merge(DockerResourceConfiguration, new PortForwardingConfiguration(resourceConfiguration));

		/// <inheritdoc />
		protected override PortForwardingBuilder Merge(PortForwardingConfiguration oldValue, PortForwardingConfiguration newValue) => new(new PortForwardingConfiguration(oldValue, newValue));

		/// <summary>
		/// Sets the OpenSSH daemon username.
		/// </summary>
		/// <param name="username">The OpenSSH daemon username.</param>
		/// <returns>A configured instance of <see cref="PortForwardingBuilder" />.</returns>
		private PortForwardingBuilder WithUsername(string username) => Merge(DockerResourceConfiguration, new PortForwardingConfiguration(username: username))
				.WithEnvironment("USERNAME", username);

		/// <summary>
		/// Sets the OpenSSH daemon password.
		/// </summary>
		/// <param name="password">The OpenSSH daemon password.</param>
		/// <returns>A configured instance of <see cref="PortForwardingBuilder" />.</returns>
		private PortForwardingBuilder WithPassword(string password) => Merge(DockerResourceConfiguration, new PortForwardingConfiguration(password: password))
				.WithEnvironment("PASSWORD", password);
	}

	/// <inheritdoc cref="ContainerConfiguration" />
	[PublicAPI]
	public sealed class PortForwardingConfiguration : ContainerConfiguration
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="PortForwardingConfiguration" /> class.
		/// </summary>
		/// <param name="username">The OpenSSH daemon username.</param>
		/// <param name="password">The OpenSSH daemon password.</param>
		public PortForwardingConfiguration(
			string? username = null,
			string? password = null)
		{
			Username = username;
			Password = password;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="PortForwardingConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public PortForwardingConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
			: base(resourceConfiguration)
		{
			// Passes the configuration upwards to the base implementations to create an updated immutable copy.
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="PortForwardingConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public PortForwardingConfiguration(IContainerConfiguration resourceConfiguration)
			: base(resourceConfiguration)
		{
			// Passes the configuration upwards to the base implementations to create an updated immutable copy.
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="PortForwardingConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public PortForwardingConfiguration(PortForwardingConfiguration resourceConfiguration)
			: this(new PortForwardingConfiguration(), resourceConfiguration)
		{
			// Passes the configuration upwards to the base implementations to create an updated immutable copy.
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="PortForwardingConfiguration" /> class.
		/// </summary>
		/// <param name="oldValue">The old Docker resource configuration.</param>
		/// <param name="newValue">The new Docker resource configuration.</param>
		public PortForwardingConfiguration(PortForwardingConfiguration oldValue, PortForwardingConfiguration newValue)
			: base(oldValue, newValue)
		{
			Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
			Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
		}

		/// <summary>
		/// Gets the OpenSSH daemon username.
		/// </summary>
		public string? Username { get; }

		/// <summary>
		/// Gets the OpenSSH daemon password.
		/// </summary>
		public string? Password { get; }
	}
}
