// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests that the steps report a request in a credential domain that selected Telnet, for a device type whose platform accepts a login dialog, that Core refuses as <c>[NT:Unsupported]</c>, which is never
/// retried: over a fake client that refuses the way Core does, and over the whole stack with the real client and the Telnet package, whose refusal the steps pass on.
/// </summary>
/// <remarks>
/// <para>
/// The steps no longer decide whether Telnet is allowed. Core does, at connect time and before a socket is opened: the Telnet package refuses while
/// <c>TelnetOptions.Allow</c> is off, and the client says which package to add when there is none. These rows therefore prove the part that belongs to the steps: the refusal is
/// mapped through the existing failure mapping to <c>Unsupported</c>, non-retriable, on every path that reaches a device, and the SSH transport is never asked in a Telnet domain.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerTelnetRejectionTests
{
	private const string REFUSAL = "Telnet is disabled. Set TelnetOptions.Allow to true to use it.";

	private const string TELNET_DOMAIN = "telnet";

	private const string OWNER = "GoldBull.NetTiller.Workflow.Steps.Tests";

	private static readonly string[] _lines = ["interface Gi0/1", "description uplink"];

	private static readonly string[] _dialogKeys = ["arista_eos", "cisco_ios", "cisco_ioswlc", "cisco_nxos", "cisco_xe", "cisco_xr", "generic", "generic_termserver", "huawei", "huawei_vrp", "juniper", "juniper_junos", "paloalto_panos", "terminal_server"];

	/// <summary>Gets every key of the built-in registry whose platform accepts a login dialog, the login of Telnet: a table of this class, not a list read from the descriptors.</summary>
	public static TheoryData<string> TelnetKeys => [.. _dialogKeys];

	private static async Task<StepFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);

	private static NetTillerConfigSteps Configs(FakeNetTillerClient client, string deviceType)
		=> TestHarness.Configs(client, TestHarness.StepOptions(), TestHarness.CoreOptions(o => o.DeviceType = deviceType));

	// A device type with a commit model needs CommitAfter to be sent at all; a device type without one refuses CommitAfter in the steps' own check.
	private static DeviceConfigOptions OptionsFor(string deviceType)
		=> (AllDrivers.Registry.Resolve(deviceType).RequiresCommitToPersist ? DeviceConfigOptions.CommitAfter : DeviceConfigOptions.None) | DeviceConfigOptions.NoDefaultErrorPattern;

	/// <summary>
	/// Asserts a Telnet refusal: <c>[NT:Unsupported]</c>, non-retriable, and naming the setting that switches Telnet on. The message is the one of the refusing
	/// component and quotes no request value.
	/// </summary>
	private static void AssertUnsupportedTelnet(StepFailureException failure)
	{
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("TelnetOptions.Allow", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>A transport factory for the name <c>ssh</c> that records its requests and fails every connection.</summary>
	private sealed class RecordingSshFactory : IDeviceTransportFactory
	{
		private readonly List<DeviceTransportRequest> _requests = [];

		/// <inheritdoc/>
		public string Name => TestProtocols.SSH;

		/// <summary>Gets the requests the factory was asked for, in order.</summary>
		public IReadOnlyList<DeviceTransportRequest> Requests => _requests;

		/// <inheritdoc/>
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(request);

			_requests.Add(request);
			throw new DeviceConnectionException("sentinel: the connection was attempted");
		}
	}

	#region The table of keys

	/// <summary>
	/// Verifies that the table of keys of this class is the set of keys whose platform accepts a login dialog, so that a platform that is added, or whose logins change, has to be put in the table or taken out of it; the rows over a
	/// fake client do not notice a stale table.
	/// </summary>
	[Fact]
	public void TelnetKeys_AreTheKeysWhosePlatformAcceptsALoginDialog()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] accepting = [.. registry.DeviceTypes.Where(key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. _dialogKeys.Order(StringComparer.Ordinal)], accepting);
	}

	#endregion

	#region Over a client that refuses like Core (fake client)

	/// <summary>
	/// Verifies, for every key whose platform accepts a login dialog, that a configuration send reaches the client (the steps keep no gate of their own) and that the refusal the client
	/// raises, the exception of the Telnet gate of Core, is reported as <c>Unsupported</c> and non-retriable, with nothing applied.
	/// </summary>
	/// <param name="deviceType">The key whose platform accepts a login dialog.</param>
	[Theory]
	[MemberData(nameof(TelnetKeys))]
	public async Task SendConfigV2Async_WhenCoreRefusesATelnetRequest_IsUnsupportedAndNonRetriable(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = static (_, _, _) => Task.FromException<ConfigResult>(new DeviceUnsupportedException(REFUSAL)) };
		NetTillerConfigSteps steps = Configs(client, deviceType);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = OptionsFor(deviceType) }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		AssertUnsupportedTelnet(failure);
		Assert.Single(client.Configs);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies that, with the Telnet check gone from the steps, the commit-model check of a device type that needs a commit runs first: a send without
	/// <c>CommitAfter</c> is rejected by the steps themselves, before the client is called.
	/// </summary>
	/// <param name="deviceType">A key of a commit-model platform that accepts a login dialog.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_OnACommitModelTypeWithoutCommitAfter_IsRejectedByTheCommitModelCheck(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, deviceType);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] ", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that a send with <c>CommitAfter</c> reaches the client for the same keys: the steps keep no gate of their own.
	/// </summary>
	/// <param name="deviceType">The key.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	public async Task SendConfigV2Async_WithCommitAfter_ReachesTheClient(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, deviceType);

		// Act
		await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Single(client.Configs);
	}

	#endregion

	#region The whole stack (real client, real Telnet package)

	private static void ConfigureCore(NetTillerOptions o)
	{
		o.Host = "sw01.example.net";
		o.Username = "netops";
		o.Password = TestHarness.PASSWORD;
	}

	// A credential domain has one session protocol: the default domain speaks the SSH double and, when the Telnet package is added, the domain keyed "telnet" speaks Telnet. Both have the same host and credentials.
	private static ServiceProvider BuildStack(RecordingSshFactory ssh, bool addTelnet, Action<INetTillerBuilder>? customize = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder netTiller = services.AddNetTillerWithDefaultDrivers(ConfigureCore).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		if (addTelnet)
		{
			_ = services.AddNetTiller(ConfigureCore, TELNET_DOMAIN).UseTelnetProtocol();
		}

		customize?.Invoke(netTiller);
		services.Configure<NetTillerStepOptions>(static options => options.AllowRequestConnectionOverride = true);
		if (addTelnet)
		{
			services.Configure<NetTillerStepOptions>(TELNET_DOMAIN, static options => options.AllowRequestConnectionOverride = true);
		}

		services.AddWorkflowWorker(builder =>
		{
			_ = builder.AddNetTillerSteps();
			if (addTelnet)
			{
				_ = builder.AddNetTillerSteps(TELNET_DOMAIN);
			}
		});
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Verifies, with the real client and the Telnet package left switched off (its default), that every step of the domain that speaks Telnet answers with
	/// <c>[NT:Unsupported]</c> (non-retriable) before anything is opened, and that the SSH transport, the protocol of the default domain, is asked by the steps of the default domain only.
	/// </summary>
	[Fact]
	public async Task Steps_InTheTelnetDomainWhileTelnetIsOff_AreUnsupportedBeforeAnythingIsOpened()
	{
		// Arrange
		RecordingSshFactory ssh = new();
		await using ServiceProvider provider = BuildStack(ssh, addTelnet: true);
		INetTillerCommandSteps commands = provider.GetRequiredKeyedService<INetTillerCommandSteps>(TELNET_DOMAIN);
		INetTillerConfigSteps configs = provider.GetRequiredKeyedService<INetTillerConfigSteps>(TELNET_DOMAIN);
		INetTillerCommandSteps sshCommands = provider.GetRequiredService<INetTillerCommandSteps>();
		DeviceConnectionOverrideV2 telnet = new(DeviceType: "cisco_ios");

		// Act
		StepFailureException send = await ThrowsFailureAsync(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("show version", telnet), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException batch = await ThrowsFailureAsync(() => commands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version", "show clock"], telnet), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException probe = await ThrowsFailureAsync(() => commands.TestConnectionV2Async(new DeviceProbeRequestV2(telnet), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException config = await ThrowsFailureAsync(() => configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname lab-1"], telnet), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException get = await ThrowsFailureAsync(() => configs.GetConfigV2Async(new DeviceGetConfigRequestV2(telnet), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException save = await ThrowsFailureAsync(() => configs.SaveConfigV2Async(new DeviceConfigSaveRequestV2(telnet), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException sshFailure = await ThrowsFailureAsync(() => sshCommands.SendCommandV2Async(new DeviceCommandRequestV2("show version", new DeviceConnectionOverrideV2(DeviceType: "cisco_ios")), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		foreach (StepFailureException failure in (StepFailureException[])[send, batch, probe, config, get, save])
		{
			AssertUnsupportedTelnet(failure);
		}

		// Only the call in the SSH domain got as far as the SSH transport (which then failed the connection).
		Assert.StartsWith("[NT:ConnectFailed] ", sshFailure.Message, StringComparison.Ordinal);
		Assert.Equal("cisco_ios", Assert.Single(ssh.Requests).DeviceType);
	}

	/// <summary>
	/// Verifies that a credential domain that selected no session protocol at all answers with <c>[NT:Unsupported]</c>, non-retriable, pointing at the <c>Use...Protocol</c> verbs, and that nothing is opened.
	/// </summary>
	[Fact]
	public async Task Steps_InADomainWithoutAProtocol_AreUnsupportedAndPointAtTheUseProtocolVerbs()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(ConfigureCore);
		services.Configure<NetTillerStepOptions>(static options => options.AllowRequestConnectionOverride = true);
		services.AddWorkflowWorker(static builder => _ = builder.AddNetTillerSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerCommandSteps commands = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("show version", new DeviceConnectionOverrideV2(DeviceType: "cisco_ios")), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Use...Protocol", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a custom driver registered through <c>ConfigureDrivers</c> whose platform accepts a login dialog is refused by Core in the Telnet domain, and reported by the steps, as well.
	/// </summary>
	[Fact]
	public async Task Steps_WithACustomTelnetDriver_AreUnsupportedBeforeAnythingIsOpened()
	{
		// Arrange
		RecordingSshFactory ssh = new();
		await using ServiceProvider provider = BuildStack(ssh, addTelnet: true, static netTiller => netTiller.ConfigureDrivers(static drivers => drivers.AddTelnetGenericDriver("acme_os")));
		INetTillerCommandSteps commands = provider.GetRequiredKeyedService<INetTillerCommandSteps>(TELNET_DOMAIN);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("uname", new DeviceConnectionOverrideV2(DeviceType: "acme_os")), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		AssertUnsupportedTelnet(failure);
		Assert.Empty(ssh.Requests);
	}

	#endregion
}
