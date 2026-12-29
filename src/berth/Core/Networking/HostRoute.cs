using System.Net.NetworkInformation;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Connects the Windows engine with the Linux engines of the same machine through the Windows host.
/// </summary>
/// <remarks>
/// A Linux stand-in reaches a Windows service at its published port: on the host loopback name from <c>wslc</c>, and on
/// the address of the host from <c>wsl</c>. A Windows stand-in reaches a Linux service, whose port is published on the
/// loopback address, through a relay of this process that listens on the gateway address of the NAT network only.
/// </remarks>
internal sealed partial class HostRoute : IStandInRoute
{
	// The port of the SSH server of a tunnel stand-in, or the next one that the service does not use.
	private const ushort TUNNEL_PORT = 2222;

	private readonly ILogger _logger;

	private readonly Func<IPAddress, IPNetwork, CancellationToken, Task> _allowInbound;

	private readonly Func<IPAddress?> _getHostAddress;

	private readonly Func<IPAddress, int?> _getPrefixLength;

	private readonly Func<IPAddress, IPEndPoint, (int Port, IAsyncDisposable Relay)> _startRelay;

	private readonly Func<string> _getWindowsTag;

	private readonly Func<string?> _getWslcBinding;

	private readonly Func<string?> _getWslcHostName;

	private readonly Func<int, string, IReadOnlyList<(ushort Listen, ushort Target)>, CancellationToken, Task<IAsyncDisposable>> _openTunnel;

	public HostRoute(
		ILogger logger,
		Func<IPAddress, IPNetwork, CancellationToken, Task> allowInbound,
		Func<IPAddress?> getHostAddress,
		Func<IPAddress, int?> getPrefixLength,
		Func<IPAddress, IPEndPoint, (int Port, IAsyncDisposable Relay)> startRelay,
		Func<string> getWindowsTag,
		Func<string?> getWslcBinding,
		Func<string?> getWslcHostName,
		Func<int, string, IReadOnlyList<(ushort Listen, ushort Target)>, CancellationToken, Task<IAsyncDisposable>> openTunnel)
	{
		ArgumentNullException.ThrowIfNull(logger);
		ArgumentNullException.ThrowIfNull(allowInbound);
		ArgumentNullException.ThrowIfNull(getHostAddress);
		ArgumentNullException.ThrowIfNull(getPrefixLength);
		ArgumentNullException.ThrowIfNull(startRelay);
		ArgumentNullException.ThrowIfNull(getWindowsTag);
		ArgumentNullException.ThrowIfNull(getWslcBinding);
		ArgumentNullException.ThrowIfNull(getWslcHostName);
		ArgumentNullException.ThrowIfNull(openTunnel);

		_logger = logger;
		_allowInbound = allowInbound;
		_getHostAddress = getHostAddress;
		_getPrefixLength = getPrefixLength;
		_startRelay = startRelay;
		_getWindowsTag = getWindowsTag;
		_getWslcBinding = getWslcBinding;
		_getWslcHostName = getWslcHostName;
		_openTunnel = openTunnel;
	}

	/// <summary>
	/// Creates the route of this machine.
	/// </summary>
	/// <param name="logger">The logger.</param>
	/// <returns>The route.</returns>
	public static HostRoute Create(ILogger logger)
		=> new(
			logger,
			AllowInboundAsync,
			FindHostAddress,
			FindPrefixLength,
			static (address, target) =>
			{
				TcpRelay relay = TcpRelay.Start(address, WindowsFirewall.FIRST_PORT, WindowsFirewall.PORT_COUNT, target);
				return (relay.Port, relay);
			},
			static () => WindowsHostImage.TagFor(Environment.OSVersion.Version),
			static () => WslcSettings.ReadDefaultBindingAddress(WslcSettings.DefaultPath),
			static () => WslcSettings.ReadHostLoopback(WslcSettings.DefaultPath),
			static async (port, password, forwards, cancellationToken) => await SshTunnel.OpenAsync(port, password, forwards, cancellationToken).ConfigureAwait(false));

	private static Task AllowInboundAsync(IPAddress gateway, IPNetwork subnet, CancellationToken cancellationToken)
		=> OperatingSystem.IsWindows()
			? new WindowsFirewall(new CliRunner()).AllowAsync(gateway, subnet, cancellationToken)
			: throw new PlatformNotSupportedException("The Windows firewall rule of a Windows container can be added on a Windows host only.");

	/// <inheritdoc />
	public bool Connects(IContainerRuntime service, IContainerRuntime engine)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(engine);

		return (IsLocalWindows(service) && IsLinux(engine))
			|| (IsLinux(service) && IsLocalWindows(engine))
			|| (IsLinux(service) && IsLinux(engine) && service.Name != engine.Name);
	}

	/// <inheritdoc />
	public async Task<StandIn> CreateStandInAsync(ServiceMember service, IContainerRuntime engine, string network, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(engine);
		ArgumentException.ThrowIfNullOrEmpty(network);

		if (engine.Name == WindowsRuntime.RUNTIME_NAME)
		{
			return await CreateWindowsStandInAsync(service, engine, network, cancellationToken)
				.ConfigureAwait(false);
		}

		// A wslc container publishes on the loopback address of the host, which a wsl container cannot call.
		return engine.Name == WslRuntime.RUNTIME_NAME && service.Runtime.Name == WslcRuntime.RUNTIME_NAME
			? await CreateTunnelStandInAsync(service, engine, cancellationToken).ConfigureAwait(false)
			: await CreateLinuxStandInAsync(service, engine, cancellationToken).ConfigureAwait(false);
	}

	private static bool IsLinux(IContainerRuntime runtime) => runtime.Name is WslcRuntime.RUNTIME_NAME or WslRuntime.RUNTIME_NAME;

	// The routes go through this machine, so a Windows engine elsewhere has none.
	private static bool IsLocalWindows(IContainerRuntime runtime)
		=> runtime.Name == WindowsRuntime.RUNTIME_NAME && runtime.EngineEndpoint is null or { Scheme: "npipe" };

	private static IPAddress? FindHostAddress()
		=> NetworkInterface.GetAllNetworkInterfaces()
			.Where(static adapter => adapter.OperationalStatus == OperationalStatus.Up
				&& adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback
				&& !adapter.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase))
			.Select(static adapter => adapter.GetIPProperties())
			.Where(static properties => properties.GatewayAddresses.Any(static gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork && !gateway.Address.Equals(IPAddress.Any)))
			.SelectMany(static properties => properties.UnicastAddresses)
			.Select(static unicast => unicast.Address)
			.FirstOrDefault(static address => address.AddressFamily == AddressFamily.InterNetwork);

	private static int? FindPrefixLength(IPAddress address)
		=> NetworkInterface.GetAllNetworkInterfaces()
			.SelectMany(static adapter => adapter.GetIPProperties().UnicastAddresses)
			.FirstOrDefault(unicast => unicast.Address.Equals(address))?.PrefixLength;

	private static async Task PullIfMissingAsync(IContainerRuntime engine, string image, CancellationToken cancellationToken)
	{
		try
		{
			_ = await engine.Images.InspectAsync(image, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (DockerImageNotFoundException)
		{
			await engine.Images.PullAsync(new ImagesCreateParameters { FromImage = image }, null, null, cancellationToken)
				.ConfigureAwait(false);
		}
	}

	private async Task<StandIn> CreateLinuxStandInAsync(ServiceMember service, IContainerRuntime engine, CancellationToken cancellationToken)
	{
		// Never the address of the container: the Windows engine takes the subnet of its network at random from
		// 172.16.0.0/12, where it can lie in the subnet of a wslc network, whose containers then look for it there.
		string host = engine.Name == WslcRuntime.RUNTIME_NAME
			? _getWslcHostName()
				?? throw new InvalidOperationException($"A 'wslc' container reaches a container of another engine through the host loopback name of wslc, which its settings turn off or set to no host name: remove 'session.hostLoopback' from '{WslcSettings.DefaultPath}'.")
			: _getHostAddress()?.ToString()
				?? throw new InvalidOperationException("This machine has no network adapter with a gateway, through which the 'wsl' runtime could reach a Windows container.");

		IEnumerable<(ushort, string, ushort)> forwards = service.Ports.Select(port => (port.ContainerPort, host, port.HostPort));

		await PullIfMissingAsync(engine, StandInCommands.LINUX_IMAGE, cancellationToken)
			.ConfigureAwait(false);

		return new StandIn(new CreateContainerParameters
		{
			Image = StandInCommands.LINUX_IMAGE,
			Entrypoint = ["/bin/sh", "-c"],
			Cmd = [StandInCommands.Linux(forwards)],
		});
	}

	// The host opens the tunnel, so that nothing on it has to listen for the container and no firewall rule is needed.
	private async Task<StandIn> CreateTunnelStandInAsync(ServiceMember service, IContainerRuntime engine, CancellationToken cancellationToken)
	{
		ushort port = TUNNEL_PORT;

		while (service.Ports.Any(item => item.ContainerPort == port))
		{
			port++;
		}

		string key = string.Create(CultureInfo.InvariantCulture, $"{port}/tcp");

		// The server is published on this machine, so each stand-in gets a password nobody can guess.
		string password = RandomNumberGenerator.GetHexString(32);

		(ushort, ushort)[] forwards = [.. service.Ports.Select(static item => (item.ContainerPort, item.HostPort))];

		await PullIfMissingAsync(engine, StandInCommands.SSH_IMAGE, cancellationToken)
			.ConfigureAwait(false);

		return new StandIn(
			new CreateContainerParameters
			{
				Image = StandInCommands.SSH_IMAGE,
				Entrypoint = ["/bin/sh", "-c"],
				Cmd = [StandInCommands.SshServer(port)],
				Env = [$"PASSWORD={password}"],
				ExposedPorts = new Dictionary<string, EmptyStruct>(StringComparer.Ordinal) { [key] = default },
				HostConfig = new HostConfig
				{
					PortBindings = new Dictionary<string, IList<PortBinding>>(StringComparer.Ordinal) { [key] = [new PortBinding { HostPort = string.Empty }] },
				},
			},
			ConnectPort: port,
			Connect: (published, token) => _openTunnel(published, password, forwards, token));
	}

	private async Task<StandIn> CreateWindowsStandInAsync(ServiceMember service, IContainerRuntime engine, string network, CancellationToken cancellationToken)
	{
		(IPAddress gateway, IPNetwork reported) = await engine.Networks.GetAddressAsync(network, cancellationToken)
			.ConfigureAwait(false);

		IPNetwork subnet = SubnetOf(gateway, reported, network);

		string image = StandInCommands.WindowsImage(_getWindowsTag());

		await PullIfMissingAsync(engine, image, cancellationToken)
			.ConfigureAwait(false);

		await _allowInbound(gateway, subnet, cancellationToken)
			.ConfigureAwait(false);

		if (service.Runtime.Name == WslcRuntime.RUNTIME_NAME && _getWslcBinding() is { } binding && !(IPAddress.TryParse(binding, out IPAddress? bound) && IPAddress.IsLoopback(bound)))
		{
			LogWideBinding(_logger, binding);
		}

		(IAsyncDisposable relays, List<(ushort, string, ushort)> forwards) = await StartRelaysAsync(service, gateway)
			.ConfigureAwait(false);

		string script = StandInCommands.Windows(forwards);

		return new StandIn(
			new CreateContainerParameters
			{
				Image = image,
				Cmd = ["powershell.exe", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script))],
			},
			relays,
			StandInCommands.READY_MESSAGE);
	}

	// The Windows engine reports 0.0.0.0/0 for a network made without a subnet, which a firewall rule would take as no
	// address at all, so the host's adapter on the network tells the subnet.
	private IPNetwork SubnetOf(IPAddress gateway, IPNetwork reported, string network)
	{
		if (reported.PrefixLength > 0)
		{
			return reported;
		}

		int length = _getPrefixLength(gateway) is int found and > 0
			? found
			: throw new InvalidOperationException($"The Windows engine reports no subnet of the network '{network}', and no adapter of this machine tells the one of its gateway {gateway}.");

		byte[] address = gateway.GetAddressBytes();

		for (int bit = length; bit < address.Length * 8; bit++)
		{
			address[bit / 8] &= (byte)~(0x80 >> (bit % 8));
		}

		return new IPNetwork(new IPAddress(address), length);
	}

	// One relay for each published port, listening on the gateway address only.
	private async Task<(IAsyncDisposable Relays, List<(ushort, string, ushort)> Forwards)> StartRelaysAsync(ServiceMember service, IPAddress gateway)
	{
		Relays relays = new();
		List<(ushort, string, ushort)> forwards = [];
		bool started = false;

		try
		{
			foreach (ServicePort port in service.Ports)
			{
				(int relayPort, IAsyncDisposable relay) = _startRelay(gateway, new IPEndPoint(IPAddress.Loopback, port.HostPort));
				relays.Add(relay);
				forwards.Add((port.ContainerPort, gateway.ToString(), (ushort)relayPort));
			}

			started = true;
			return (relays, forwards);
		}
		finally
		{
			if (!started)
			{
				await relays.DisposeAsync()
					.ConfigureAwait(false);
			}
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The wslc settings publish ports on {Address}, so services of test containers can be reached from other machines; remove defaultBindingAddress to keep them on this machine")]
	private static partial void LogWideBinding(ILogger logger, string address);

	private sealed class Relays : IAsyncDisposable
	{
		private readonly List<IAsyncDisposable> _relays = [];

		public void Add(IAsyncDisposable relay) => _relays.Add(relay);

		public async ValueTask DisposeAsync()
		{
			foreach (IAsyncDisposable relay in _relays)
			{
				await relay.DisposeAsync()
					.ConfigureAwait(false);
			}

			_relays.Clear();
		}
	}
}
