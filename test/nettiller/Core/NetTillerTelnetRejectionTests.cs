// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that a call in a credential domain that selected the Telnet protocol, for a device type whose platform accepts a login dialog, is handed to the transport named <c>telnet</c> and nowhere else, and that the refusal of that
/// transport (Telnet is off until <c>TelnetOptions.Allow</c> is set) reaches the caller unchanged, with nothing opened behind it.
/// </summary>
/// <remarks>
/// <para>
/// The client does not decide whether Telnet is allowed: the Telnet package does, at connect time and before a socket is opened. These rows therefore use a transport named <c>telnet</c> that
/// refuses like the package does (<see cref="TelnetGate"/>) and prove what is the client's part: the protocol of the domain picks the transport, the SSH transport is never asked in a Telnet domain, a refusal
/// is the exception of the transport whichever operation runs, a platform that does not accept a login dialog is refused before any transport is asked, and a domain that selected SSH is unaffected by the same table. The real transport, its message, and the proof that no socket is opened are tested in
/// the Telnet package (<c>TelnetClientSeamTests</c> and <c>TelnetFactoryTests</c> in <c>NetTiller.Protocol.Telnet.Tests</c>). The rows of IOS-XR and ASA are in <c>NetTillerTelnetRejectionTests.Xr.cs</c>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerTelnetRejectionTests : IDisposable
{
	private const string HOST = "device.example.com";

	private static readonly string[] _lines = ["hostname lab-1"];

	private static readonly string[] _dialogKeys = ["arista_eos", "cisco_ios", "cisco_ioswlc", "cisco_nxos", "cisco_xe", "cisco_xr", "generic", "generic_termserver", "huawei", "huawei_vrp", "juniper", "juniper_junos", "paloalto_panos", "terminal_server"];

	private static readonly string[] _transportOnlyKeys = ["brocade_vyos", "cisco_asa", "fortinet", "frr", "huawei_vrpv8", "linux", "mikrotik_routeros", "nokia_srl", "vyatta_vyos", "vyos"];

	// The platform of a device without a shell takes no session protocol at all.
	private static readonly string[] _shellLessKeys = ["endpoint_only"];

	private readonly ManualTimeProvider _time = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets every key of the built-in registry whose platform accepts a login dialog, the login of Telnet: a table of this class, not a list read from the descriptors.</summary>
	public static TheoryData<string> TelnetKeys => [.. _dialogKeys];

	/// <summary>Gets every key of the built-in registry whose platform does not accept a login dialog: a table of this class, not a list read from the descriptors.</summary>
	public static TheoryData<string> NoTelnetKeys => [.. _transportOnlyKeys];

	/// <summary>Gets every key of the built-in registry whose platform has a shell.</summary>
	public static TheoryData<string> ShellKeys => [.. _dialogKeys, .. _transportOnlyKeys];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private sealed record Harness(INetTillerClient Client, ScriptedTransportFactory Ssh, TelnetGate Telnet, ClientRig Rig);

	private Harness CreateHarness(string? optionsDeviceType = null, DeviceDriverRegistry? registry = null, bool allowTelnet = false, TransportDescriptor? transport = null)
	{
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		TelnetGate telnet = new() { Allow = allowTelnet };
		ClientRig rig = new(
			configure: options => options.DeviceType = optionsDeviceType,
			credentials: new RecordingCredentialProvider(null),
			registry: registry,
			sessions: new DeviceSessionFactory([ssh, telnet]),
			time: _time,
			transport: transport ?? TransportDescriptor.ForTelnetLike());
		_disposables.Add(rig);
		return new Harness(rig.Client, ssh, telnet, rig);
	}

	private static void AssertNothingWasOpened(Harness h)
	{
		Assert.Empty(h.Ssh.Requests);
		Assert.Empty(h.Ssh.Transports);
	}

	private static void AssertTelnetRefusal(DeviceUnsupportedException failure) =>
		Assert.Equal(TelnetGate.REFUSAL, failure.Message);

	/// <summary>A transport named <c>telnet</c> that refuses while Telnet is off, as the transport of the Telnet package does, and that stops at a sentinel once it is on.</summary>
	private sealed class TelnetGate : IDeviceTransportFactory
	{
		/// <summary>The message of the refusal.</summary>
		internal const string REFUSAL = "Telnet is disabled. Set TelnetOptions.Allow to true to use it.";

		private readonly List<DeviceTransportRequest> _requests = [];

		/// <inheritdoc/>
		public string Name => TestProtocols.TELNET;

		/// <summary>Gets or sets whether Telnet is allowed.</summary>
		public bool Allow { get; set; }

		/// <summary>Gets the requests the transport was asked for, in order, also the refused ones.</summary>
		public IReadOnlyList<DeviceTransportRequest> Requests => _requests;

		/// <inheritdoc/>
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(request);

			_requests.Add(request);
			return Allow
				? throw new InvalidOperationException("sentinel: the telnet transport was reached.")
				: throw new DeviceUnsupportedException(REFUSAL);
		}
	}

	#region The tables of keys

	/// <summary>
	/// Verifies that the tables of this class hold every key of the built-in registry, each in exactly one table, and that the table of the dialog keys is the set of keys whose platform accepts a login dialog, so that a platform
	/// that is added, or whose logins change, has to be put in a table or moved to the other; the rows below run the whole stack and do not notice a stale table.
	/// </summary>
	[Fact]
	public void KeyTables_AreTheKeysOfTheRegistry_EachInExactlyOneTable()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] registered = [.. registry.DeviceTypes.Order(StringComparer.Ordinal)];
		string[] accepting = [.. registered.Where(key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog))];
		string[] tabled = [.. _dialogKeys.Concat(_transportOnlyKeys).Concat(_shellLessKeys).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(registered, tabled);
		Assert.Equal([.. _dialogKeys.Order(StringComparer.Ordinal)], accepting);
	}

	#endregion

	#region Every key whose platform accepts a login dialog is handed to the telnet transport, and refused there

	/// <summary>
	/// Verifies, for every key whose platform accepts a login dialog, that a command is refused in a Telnet domain with the exception of the telnet transport, that the transport was asked exactly once, and that nothing else was opened.
	/// </summary>
	/// <param name="deviceType">The key whose platform accepts a login dialog.</param>
	[Theory]
	[MemberData(nameof(TelnetKeys))]
	public async Task SendCommandAsync_OverTheTelnetProtocol_IsRefusedBeforeAnythingIsOpened(string deviceType)
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: deviceType), "show version", cancellationToken: Ct));

		// Assert
		AssertTelnetRefusal(failure);
		Assert.Equal(deviceType, Assert.Single(h.Telnet.Requests).DeviceType);
		AssertNothingWasOpened(h);
	}

	/// <summary>
	/// Verifies, for every registered key, that in a domain that selected SSH the connection is attempted normally: the SSH transport is asked once, with that device type, and the telnet transport is never asked.
	/// </summary>
	/// <param name="deviceType">The key.</param>
	[Theory]
	[MemberData(nameof(ShellKeys))]
	public async Task SendCommandAsync_OverTheSshProtocol_StillConnects(string deviceType)
	{
		// Arrange
		Harness h = CreateHarness(transport: TransportDescriptor.ForSshLike());
		h.Ssh.FailNext(new DeviceConnectionException("sentinel: the connection was attempted"));

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => h.Client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: deviceType), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal("sentinel: the connection was attempted", failure.Message);
		Assert.Equal(deviceType, Assert.Single(h.Ssh.Requests).DeviceType);
		Assert.Empty(h.Telnet.Requests);
	}

	/// <summary>
	/// Verifies, for every key whose platform does not accept a login dialog, that a Telnet domain is refused with the fixed text of the driver before any transport is asked.
	/// </summary>
	/// <param name="deviceType">The key whose platform does not accept a login dialog.</param>
	[Theory]
	[MemberData(nameof(NoTelnetKeys))]
	public async Task SendCommandAsync_OverTheTelnetProtocolWithAPlatformThatDoesNotAcceptADialog_IsRefusedBeforeATransportIsAsked(string deviceType)
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: deviceType), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(ProtocolSupport.NOT_SUPPORTED, failure.Message);
		Assert.Empty(h.Telnet.Requests);
		AssertNothingWasOpened(h);
	}

	#endregion

	#region Every operation

	/// <summary>
	/// Verifies that every operation of the client that can run refuses in a Telnet domain with the exception of the telnet transport and opens nothing, whether the device type comes from the target or
	/// from the options.
	/// </summary>
	/// <param name="operation">The operation to run.</param>
	/// <param name="fromOptions">Whether the device type is configured in the options instead of addressed by the target.</param>
	[Theory]
	[InlineData("SendCommand", false)]
	[InlineData("SendCommand", true)]
	[InlineData("SendCommands", false)]
	[InlineData("GetConfig", false)]
	[InlineData("GetConfigWithCommand", false)]
	[InlineData("GetConfigWithCommand", true)]
	[InlineData("SendConfig", false)]
	[InlineData("SendConfig", true)]
	[InlineData("TestConnection", false)]
	[InlineData("TestConnection", true)]
	[InlineData("Execute", false)]
	[InlineData("TransferFile", false)]
	public async Task Operations_OverTheTelnetProtocol_AreRefusedBeforeAnythingIsOpened(string operation, bool fromOptions)
	{
		// Arrange
		const string deviceType = "cisco_ios";
		Harness h = CreateHarness(optionsDeviceType: fromOptions ? deviceType : null);
		DeviceTarget target = fromOptions ? new DeviceTarget(HOST) : new DeviceTarget(HOST, DeviceType: deviceType);

		// Act
		Task Run() => operation switch
		{
			"SendCommand" => h.Client.SendCommandAsync(target, "show version", cancellationToken: Ct),
			"SendCommands" => h.Client.SendCommandsAsync(target, ["show version", "show clock"], cancellationToken: Ct),
			"GetConfig" => h.Client.GetConfigAsync(target, cancellationToken: Ct),
			"GetConfigWithCommand" => h.Client.GetConfigAsync(target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config" }, Ct),
			"SendConfig" => h.Client.SendConfigAsync(target, _lines, cancellationToken: Ct),
			"TestConnection" => h.Client.TestConnectionAsync(target, Ct),
			"Execute" => h.Client.ExecuteAsync(target, static (_, _) => Task.FromResult(1), Ct),
			"TransferFile" => h.Client.TransferFileAsync(target, new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "flash:/config.txt", LocalPath = "config.txt" }, Ct),
			_ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown operation."),
		};

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(Run);

		// Assert
		if (operation == "TransferFile")
		{
			// A transfer is refused by its own pre-flight, before the transport is asked, so the refusal is the one of the transfer and not the one of the telnet transport.
			Assert.Equal("File transfer is not supported over the session protocol of this credential domain, which has no file channel. Select a protocol that carries one with the matching Use...Protocol verb.", failure.Message);
			Assert.Empty(h.Telnet.Requests);
		}
		else
		{
			AssertTelnetRefusal(failure);
		}

		AssertNothingWasOpened(h);
	}

	/// <summary>
	/// Verifies that a probe throws in a Telnet domain instead of reporting <c>Connected = false</c>: it is a configuration problem,
	/// like an unsupported device type, and only failures that happen while connecting are reported in the result.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_OverTheTelnetProtocol_ThrowsLikeAnyConfigurationError()
	{
		// Arrange
		Harness h = CreateHarness();
		Harness unknown = CreateHarness();

		// Act
		DeviceUnsupportedException telnet = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.TestConnectionAsync(new DeviceTarget(HOST, DeviceType: "arista_eos"), Ct));
		DeviceUnsupportedException noSuchType = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => unknown.Client.TestConnectionAsync(new DeviceTarget(HOST, DeviceType: "no_such_platform"), Ct));

		// Assert
		Assert.Contains("Telnet", telnet.Message, StringComparison.Ordinal);
		Assert.Contains("Unsupported device type", noSuchType.Message, StringComparison.Ordinal);
		AssertNothingWasOpened(h);
	}

	/// <summary>
	/// Verifies that a valid request for a platform with a commit model is refused over Telnet and for nothing else: the request is committed, so the pre-flight has nothing to say, and the
	/// exception is the one of the telnet transport. (The pre-flight comes first, before anything is opened.)
	/// </summary>
	/// <param name="deviceType">A key whose platform has a commit model and accepts a login dialog.</param>
	/// <param name="operation">The operation to run.</param>
	[Theory]
	[InlineData("juniper_junos", "SendConfig")]
	[InlineData("cisco_xr", "SendConfig")]
	[InlineData("generic", "GetConfig")]
	public async Task Operations_OverTheTelnetProtocol_ReportTelnetBeforeTheOtherPreChecks(string deviceType, string operation)
	{
		// Arrange
		Harness h = CreateHarness();
		DeviceTarget target = new(HOST, DeviceType: deviceType);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => operation switch
		{
			"SendConfig" => h.Client.SendConfigAsync(target, _lines, new ConfigOptions { CommitAfter = true }, Ct),
			"GetConfig" => h.Client.GetConfigAsync(target, cancellationToken: Ct),
			_ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown operation."),
		});

		// Assert
		AssertTelnetRefusal(failure);
		AssertNothingWasOpened(h);
	}

	/// <summary>
	/// Verifies that a caller that supplies its own credentials is refused just the same, and that an empty command list still returns
	/// without connecting (nothing changes for it).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithTargetCredentialsOverTelnet_IsRefused()
	{
		// Arrange
		Harness h = CreateHarness();
		DeviceTarget target = new(HOST, DeviceType: "huawei", Credentials: new DeviceCredentials("u", "p"));

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendCommandAsync(target, "display version", cancellationToken: Ct));
		IReadOnlyList<CommandResult> none = await h.Client.SendCommandsAsync(target, [], cancellationToken: Ct);

		// Assert
		Assert.Empty(none);
		AssertNothingWasOpened(h);
	}

	#endregion

	#region Custom drivers and dependency injection

	/// <summary>
	/// Verifies that a custom driver whose platform accepts a login dialog, added to a registry, is handed to the telnet transport like the built-in ones, while the driver still resolves.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithACustomTelnetDriver_IsRefusedBeforeAnythingIsOpened()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add("acme_os", static () => new TerminalServerDriver()).Build();
		Harness h = CreateHarness(registry: registry);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: "acme_os"), "show version", cancellationToken: Ct));

		// Assert
		AssertTelnetRefusal(failure);
		Assert.Equal("acme_os", Assert.Single(h.Telnet.Requests).DeviceType);
		AssertNothingWasOpened(h);
		Assert.NotNull(registry.Resolve("acme_os"));
	}

	/// <summary>
	/// Verifies the same through the DI registration: a driver added with <c>ConfigureDrivers</c> whose platform accepts a login dialog reaches the transport registered as <c>telnet</c> and not the SSH one, and the
	/// refusal of that transport is what the registered client reports.
	/// </summary>
	[Fact]
	public async Task ConfigureDrivers_WithACustomDriverThatAcceptsADialogLogin_IsRefusedByTheRegisteredClient()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		TelnetGate telnet = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceTransportFactory>(ssh);
		services.AddSingleton<IDeviceTransportFactory>(telnet);
		services.AddSingleton(TransportDescriptor.ForTelnetLike());
		services.AddNetTillerWithDefaultDrivers(static o =>
		{
			o.Username = "netops";
			o.Password = TestSessions.PASSWORD;
			o.Port = 23;
		}).ConfigureDrivers(static drivers => drivers.AddDriver("acme_os", static () => new TerminalServerDriver()));
		await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: "acme_os"), "show version", cancellationToken: Ct));
		DeviceUnsupportedException builtIn = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: "cisco_ios"), "show version", cancellationToken: Ct));

		// Assert
		AssertTelnetRefusal(failure);
		AssertTelnetRefusal(builtIn);
		Assert.Equal(["acme_os", "cisco_ios"], telnet.Requests.Select(static request => request.DeviceType));
		Assert.Empty(ssh.Requests);
	}

	#endregion

	#region Telnet allowed

	/// <summary>
	/// Verifies that once the telnet transport allows Telnet the client proceeds past the refusal: the failure changes from <see cref="DeviceUnsupportedException"/> to whatever the transport reports, proving the
	/// client actually tried to connect instead of refusing first.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAllowTelnetOverTelnet_ProceedsToConnect()
	{
		// Arrange
		Harness h = CreateHarness(allowTelnet: true);

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => h.Client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: "cisco_ios"), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal("sentinel: the telnet transport was reached.", failure.Message);
		Assert.Single(h.Telnet.Requests);
		Assert.Empty(h.Ssh.Requests);
	}

	/// <summary>
	/// Verifies that allowing Telnet never lifts the separate, unconditional refusal of a file transfer: the descriptor of the Telnet-like protocol has no file channel, even for a credential domain that allows Telnet shell sessions.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WithAllowTelnetOverTelnet_IsStillRefused()
	{
		// Arrange
		Harness h = CreateHarness(allowTelnet: true);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => h.Client.TransferFileAsync(
				new DeviceTarget(HOST, DeviceType: "cisco_ios"),
				new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "flash:/config.txt", LocalPath = "config.txt" },
				Ct));

		// Assert
		Assert.Contains("which has no file channel", failure.Message, StringComparison.Ordinal);
		Assert.Empty(h.Telnet.Requests);
		AssertNothingWasOpened(h);
	}

	#endregion
}
