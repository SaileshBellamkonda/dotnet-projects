// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="NetTillerCommandActivities.GetPortProfileV2Async"/>: the activity that hands the port-state profile of a platform to the port-down orchestration as plain data, from the driver registry of the worker
/// through the reader of the profiles project, without opening a connection.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerPortProfileActivityTests
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static readonly PortStateProfile _acmeProfile = new()
	{
		StatusCommand = "acme show port {interface}",
		DiagnosticCommands = ["acme show port {interface}", "acme show port {interface} counters"],
		ShutdownCommands = ["acme port {interface} down"],
		NoShutdownCommands = ["acme port {interface} up"],
		AdminDownPatterns = [@"^Port \S+ is disabled\b"],
		OperUpPatterns = [@"^Port \S+ link up\b"],
		OperDownPatterns = [@"^Port \S+ link down\b"],
		NotFoundPatterns = [@"^No such port\b"],
		NamePattern = @"^Port (?<name>\S+) ",
		ExceptDeviceTypes = ["acme_legacy"],
	};

	// The platform of a plug-in: its descriptor carries the profile as an extension, and it has the commit model of IOS-XR (a candidate of the session, taken from the descriptor of that platform so that it is a valid one),
	// from which the reader derives that a change needs a commit and that the candidate is not shared.
	private static readonly PlatformDescriptor _acme = Candidate().WithExtension(_acmeProfile);

	private static readonly ResolvedPortStateProfile _acmeState = new(_acmeProfile, CommitAfter: true, SharedCandidate: false);

	// A profile that a host attaches to a platform: other commands than any the platform has of its own.
	private static PortStateProfile Attached() => new()
	{
		StatusCommand = "site show port {interface}",
		DiagnosticCommands = ["site show port {interface}", "site show port {interface} counters"],
		ShutdownCommands = ["site port {interface} down"],
		NoShutdownCommands = ["site port {interface} up"],
		AdminDownPatterns = [@"^Port \S+ is disabled\b"],
		OperUpPatterns = [@"^Port \S+ link up\b"],
		OperDownPatterns = [@"^Port \S+ link down\b"],
		NotFoundPatterns = [@"^No such port\b"],
	};

	private static PlatformDescriptor Candidate()
	{
		Assert.True(AllDrivers.Registry.TryGetPlatform("cisco_xr", out PlatformDescriptor? candidate));
		return candidate with { Name = "acme_os", Aliases = [], Detection = [] };
	}

	private static DeviceDriverRegistry AcmeRegistry() => TestRegistries.Build(static drivers => drivers
		.AddDriver(_acme, static () => new AcmeDriver())
		.AddAlias("acme_legacy", "acme_os")
		.AddDriver(new PlatformDescriptor { Name = "broken_os" }, static () => throw new InvalidOperationException("The factory of the driver failed.")));

	private static string? Text(PortProfileV2? profile) => profile is null ? null : _converter.Serialize(profile);

	private static (NetTillerCommandActivities Activities, FakeNetTillerClient Client) Create(DeviceDriverRegistry? registry = null, Action<NetTillerOptions>? configure = null, Action<NetTillerActivityOptions>? configureActivities = null)
	{
		FakeNetTillerClient client = new();
		NetTillerCommandActivities activities = TestHarness.Commands(client, activityOptions: TestHarness.ActivityOptions(configureActivities), coreOptions: TestHarness.CoreOptions(configure), registry: registry);
		return (activities, client);
	}

	private static void AssertNoDeviceWasContacted(FakeNetTillerClient client)
	{
		Assert.Empty(client.Commands);
		Assert.Empty(client.Configs);
		Assert.Empty(client.ConfigReads);
		Assert.Empty(client.Probes);
		Assert.Empty(client.Transfers);
		Assert.Empty(client.Detections);
	}

	private sealed class AcmeDriver() : DeviceDriver(_acme);

	/// <summary>
	/// Verifies that a built-in platform is answered with the data of its descriptor, as the mapper writes it, for the device type, other letter case and white space, and that nothing is sent to a device.
	/// </summary>
	/// <param name="deviceType">The device type the request names.</param>
	/// <param name="platform">The device type whose descriptor is expected.</param>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("CISCO_XE", "cisco_xe")]
	[InlineData("Frr", "frr")]
	[InlineData("nokia_srl", "nokia_srl")]
	[InlineData("mikrotik_routeros", "mikrotik_routeros")]
	[InlineData("juniper", "juniper")]
	[InlineData("linux", "linux")]
	[InlineData("brocade_vyos", "brocade_vyos")]
	public async Task GetPortProfileV2Async_ABuiltInPlatform_ReturnsTheProfileOfItsDescriptor(string deviceType, string platform)
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeNetTillerClient client) = Create();
		PortProfileV2 expected = PortProfileMapper.ToDto(AllDrivers.Registry.GetPortStateProfile(platform)!);

		// Act
		PortProfileResultV2 result = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: deviceType))).ConfigureAwait(true);

		// Assert
		Assert.NotNull(result.Profile);
		Assert.Equal(Text(expected), Text(result.Profile));
		AssertNoDeviceWasContacted(client);
	}

	/// <summary>
	/// Verifies that a platform without a profile (the generic driver, the terminal servers, the wireless controller that shares the descriptor of Cisco IOS, a device type nobody registered) is answered with no profile,
	/// which is an answer and not a failure.
	/// </summary>
	/// <param name="deviceType">The device type the request names.</param>
	[Theory]
	[InlineData("generic")]
	[InlineData("terminal_server")]
	[InlineData("cisco_ioswlc")]
	[InlineData("CISCO_IOSWLC")]
	[InlineData("no_such_platform")]
	public async Task GetPortProfileV2Async_APlatformWithoutAProfile_ReturnsNone(string deviceType)
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeNetTillerClient client) = Create();

		// Act
		PortProfileResultV2 result = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: deviceType))).ConfigureAwait(true);

		// Assert
		Assert.Null(result.Profile);
		AssertNoDeviceWasContacted(client);
	}

	/// <summary>
	/// Verifies that a request that names no device type is answered for the device type the credential domain is configured with, as every other activity resolves it, and with no profile when the domain configures none.
	/// </summary>
	/// <param name="configured">The configured device type.</param>
	/// <param name="platform">The device type whose descriptor is expected, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData("frr", "frr")]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData(null, null)]
	public async Task GetPortProfileV2Async_WithoutADeviceType_UsesTheConfiguredOne(string? configured, string? platform)
	{
		// Arrange
		(NetTillerCommandActivities activities, _) = Create(configure: options => options.DeviceType = configured);
		string? expected = platform is null ? null : Text(PortProfileMapper.ToDto(AllDrivers.Registry.GetPortStateProfile(platform)!));

		// Act
		PortProfileResultV2 withoutConnection = await activities.GetPortProfileV2Async(new PortProfileRequestV2()).ConfigureAwait(true);
		PortProfileResultV2 withHostOnly = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(Host: TestHarness.HOST))).ConfigureAwait(true);

		// Assert
		Assert.Equal(expected, Text(withoutConnection.Profile));
		Assert.Equal(expected, Text(withHostOnly.Profile));
	}

	/// <summary>
	/// Verifies that the activity reads the driver registry of the worker, so a platform that a plug-in registered is answered with the profile its descriptor carries, under its name, in any case, and that
	/// the device types its profile excludes are answered with none, which is what the registry of the Core client does for a device type.
	/// </summary>
	/// <param name="deviceType">The device type the request names.</param>
	/// <param name="served">Whether the profile of the plug-in is expected.</param>
	[Theory]
	[InlineData("acme_os", true)]
	[InlineData("ACME_OS", true)]
	[InlineData("acme_legacy", false)]
	public async Task GetPortProfileV2Async_APlatformOfTheWorkersRegistry_ReturnsTheProfileOfItsDescriptor(string deviceType, bool served)
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeNetTillerClient client) = Create(AcmeRegistry());

		// Act
		PortProfileResultV2 result = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: deviceType))).ConfigureAwait(true);

		// Assert
		Assert.Equal(served ? Text(PortProfileMapper.ToDto(_acmeState)) : null, Text(result.Profile));
		Assert.False(AllDrivers.Registry.TryGetPlatform(deviceType, out _));
		AssertNoDeviceWasContacted(client);
	}

	/// <summary>
	/// Verifies that the answer for a platform of a plug-in is plain data: it survives the converter that writes it into the history, so the history holds all of it, and the data names the commands and the patterns of the plug-in.
	/// </summary>
	[Fact]
	public async Task GetPortProfileV2Async_APluginPlatform_AnswersWithDataThatSurvivesTheHistory()
	{
		// Arrange
		(NetTillerCommandActivities activities, _) = Create(AcmeRegistry());

		// Act
		PortProfileResultV2 result = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: "acme_os"))).ConfigureAwait(true);
		PortProfileResultV2 recorded = _converter.Deserialize<PortProfileResultV2>(_converter.Serialize(result));

		// Assert
		Assert.NotNull(recorded.Profile);
		Assert.Equal("acme show port {interface}", recorded.Profile.StatusCommand);
		Assert.Equal(["acme port {interface} down"], recorded.Profile.ShutdownCommands);
		Assert.Equal(["acme port {interface} up"], recorded.Profile.NoShutdownCommands);
		Assert.Equal([@"^Port \S+ link down\b"], recorded.Profile.OperDownPatterns);
		Assert.Equal(@"^Port (?<name>\S+) ", recorded.Profile.NamePattern);
		Assert.True(recorded.Profile.CommitAfter);
		Assert.Equal(["acme_legacy"], recorded.Profile.ExceptDeviceTypes);
	}

	// The activity as a host registers it: the container, a NetTiller builder that the test configures, and the worker activities; the activity reads the registry that the container builds from the customizations.
	private static ServiceProvider Register(string deviceType, Action<INetTillerBuilder> configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(options =>
		{
			options.Host = "host-from-app";
			options.DeviceType = deviceType;
		});
		configure(builder);
		services.Configure<NetTillerActivityOptions>(static options => options.AllowRequestConnectionOverride = true);
		services.AddDurableTaskWorker(worker => worker.AddNetTillerActivities());
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Verifies that a profile attached to a built-in platform with <c>AddPortStateProfile</c> is the profile the activity serves for every key of the platform that holds none of its own, with the flags derived from the
	/// commit model of the platform (the generic platform commits at once), and that the other built-in platforms keep their own. The generic platform is the built-in platform that holds no profile of its own, so nothing is replaced and the add is the only source.
	/// </summary>
	/// <param name="deviceType">The device type the request names.</param>
	[Theory]
	[InlineData("generic")]
	[InlineData("GENERIC")]
	public async Task GetPortProfileV2Async_AProfileAttachedToABuiltInPlatform_IsTheProfileTheActivityServes(string deviceType)
	{
		// Arrange
		PortStateProfile attached = Attached();
		await using ServiceProvider provider = Register("generic", builder => builder.ConfigureDrivers(drivers => drivers.AddPortStateProfile("generic", attached)));
		INetTillerCommandActivities activities = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		PortProfileResultV2 result = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: deviceType))).ConfigureAwait(true);
		PortProfileResultV2 other = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: "frr"))).ConfigureAwait(true);

		// Assert
		Assert.Equal(Text(PortProfileMapper.ToDto(new ResolvedPortStateProfile(attached, CommitAfter: false, SharedCandidate: false))), Text(result.Profile));
		Assert.Null(AllDrivers.Registry.GetPortStateProfile("generic"));
		Assert.Equal(Text(PortProfileMapper.ToDto(AllDrivers.Registry.GetPortStateProfile("frr")!)), Text(other.Profile));
	}

	/// <summary>
	/// Verifies that a profile attached with <c>UpdatePortStateProfile</c> replaces the entry of the platform's own descriptor: the activity serves the replacement, with the flags of the platform, and the device
	/// types the replacement excludes get none.
	/// </summary>
	[Fact]
	public async Task GetPortProfileV2Async_AnUpdatedProfile_ReplacesTheEntryOfTheDescriptor()
	{
		// Arrange
		PortStateProfile replacement = Attached() with { ExceptDeviceTypes = ["acme_legacy"] };
		await using ServiceProvider provider = Register(
			"acme_os",
			builder => builder.ConfigureDrivers(drivers => drivers
				.AddDriver(_acme, static () => new AcmeDriver())
				.AddAlias("acme_legacy", "acme_os")
				.UpdatePortStateProfile("acme_os", replacement)));
		INetTillerCommandActivities activities = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		PortProfileResultV2 result = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: "acme_os"))).ConfigureAwait(true);
		PortProfileResultV2 excluded = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: "acme_legacy"))).ConfigureAwait(true);

		// Assert
		Assert.Equal(Text(PortProfileMapper.ToDto(new ResolvedPortStateProfile(replacement, CommitAfter: true, SharedCandidate: false))), Text(result.Profile));
		Assert.NotEqual(Text(PortProfileMapper.ToDto(_acmeState)), Text(result.Profile));
		Assert.Null(excluded.Profile);
	}

	/// <summary>
	/// Verifies that a driver whose factory throws is classified like any other failure of the activity: the lookup can create the driver of a host or a plug-in, so the failure is raised as an activity failure with a code
	/// and not as an unclassified exception, and no device is contacted.
	/// </summary>
	[Fact]
	public async Task GetPortProfileV2Async_WhenTheFactoryOfTheDriverThrows_RaisesAClassifiedActivityFailure()
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeNetTillerClient client) = Create(AcmeRegistry());

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: "broken_os")))).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.UNKNOWN, code);
		AssertNoDeviceWasContacted(client);
	}

	/// <summary>
	/// Verifies that the override policy of the worker applies to the request like it does to the other activities: a request that names another device type than the one a domain without overrides is configured with
	/// is refused as non-retriable <c>Unsupported</c>, and one that names the configured type is answered.
	/// </summary>
	[Fact]
	public async Task GetPortProfileV2Async_WhenOverridesAreDisabled_RefusesAnotherDeviceTypeAndAnswersTheConfiguredOne()
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeNetTillerClient client) = Create(configureActivities: options => options.AllowRequestConnectionOverride = false);

		// Act
		DurableTaskFailureException refused = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: "frr")))).ConfigureAwait(true);
		PortProfileResultV2 answered = await activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(TestHarness.HOST, DeviceType: "CISCO_IOS"))).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(refused, out string? code));
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
		Assert.True(NetTillerFailure.IsNonRetriable(refused));
		Assert.Equal(Text(PortProfileMapper.ToDto(AllDrivers.Registry.GetPortStateProfile("cisco_ios")!)), Text(answered.Profile));
		AssertNoDeviceWasContacted(client);
	}

	/// <summary>
	/// Verifies that a device type that is not a name (white space around it, a space inside it, more than 64 characters) is refused with the non-retriable <c>Unsupported</c> failure by the check of the connection, like
	/// every other activity refuses it, and that no device is contacted.
	/// </summary>
	/// <param name="deviceType">The device type the request names.</param>
	[Theory]
	[InlineData("  frr  ")]
	[InlineData("cisco ios")]
	[InlineData("cisco_ios;reload")]
	public async Task GetPortProfileV2Async_ADeviceTypeThatIsNotAName_IsRefusedAsUnsupported(string deviceType)
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeNetTillerClient client) = Create();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: deviceType)))).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		AssertNoDeviceWasContacted(client);
	}

	/// <summary>
	/// Verifies that a request without a host is refused when the domain configures none, like every other activity: the profile is asked of the worker that would run the following requests.
	/// </summary>
	[Fact]
	public async Task GetPortProfileV2Async_WithoutAnyHost_IsRefusedAsUnsupported()
	{
		// Arrange
		(NetTillerCommandActivities activities, _) = Create(configure: options => options.Host = null);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetPortProfileV2Async(new PortProfileRequestV2(new DeviceConnectionOverrideV2(DeviceType: "cisco_ios")))).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, code);
	}

	/// <summary>
	/// Verifies that a missing request is refused with an argument exception.
	/// </summary>
	[Fact]
	public async Task GetPortProfileV2Async_WithoutARequest_Throws()
	{
		// Arrange
		(NetTillerCommandActivities activities, _) = Create();

		// Act & Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => activities.GetPortProfileV2Async(null!)).ConfigureAwait(true);
	}
}
