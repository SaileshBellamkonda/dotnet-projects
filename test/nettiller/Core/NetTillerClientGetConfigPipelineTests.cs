// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what <see cref="NetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> reports to the filters of the pipeline, and of the order of its steps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientGetConfigPipelineTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	/// <summary>
	/// Verifies that the retrieval of a configuration reports its own kind, one command, and the device type of the target to the filters, whichever overload is called.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_ReportsItsKindAndOneCommandToTheFilters()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("f", events);
		using ClientRig rig = new(filters: [filter], eventLog: events);
		rig.Transports.ConfigureLinux = static shell => shell.Outputs["show cfg"] = ["hostname r1"];
		ConfigRetrievalOptions retrieval = new() { Command = "show cfg" };

		// Act
		_ = await rig.Client.GetConfigAsync(Target, ConfigSource.Running, retrieval, Ct);

		// Assert
		DeviceOperationContext context = Assert.Single(filter.Contexts);
		Assert.Equal(DeviceOperationKind.GetConfig, context.Kind);
		Assert.Equal(1, context.CommandCount);
		Assert.Equal("linux", context.DeviceType);
	}

	/// <summary>
	/// Verifies that a retrieval enters the privileged mode with the secret of the options before it reads, on a platform that opens in the user mode: the device is privileged afterwards, and the command to enter it was sent.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OnAnUnprivilegedLoginWithASecret_EntersPrivilegedModeBeforeReading()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFarm farm = new(time) { CiscoStartsPrivileged = false, ConfigureCisco = static device => device.ShowOutputs["show running-config"] = ["hostname router", "end"] };
		using ClientRig rig = new(
			static options =>
			{
				options.DeviceType = "cisco_ios";
				options.PrivilegedModeSecret = "s3cret";
			},
			sessions: farm.Factory,
			time: time);

		// Act
		ConfigSnapshot snapshot = await rig.Client.GetConfigAsync(new DeviceTarget(ClientRig.HOST), ConfigSource.Running, Ct);

		// Assert
		CiscoIosScript device = Assert.Single(farm.CiscoDevices);
		Assert.True(device.Privileged);
		Assert.Contains("enable\n", farm.Factory.Transports[0].Writes);
		Assert.Equal("hostname router\nend", snapshot.Text);
	}

	/// <summary>
	/// Verifies that a retrieval that can never succeed fails before the filters run, a lease is taken or a transport is created: the platform has no command and the caller named none, and the keyed hash is
	/// switched on without a key.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheRequestCanNeverSucceed_FailsBeforeAnyStep()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("f", events);
		using ClientRig rig = new(filters: [filter], eventLog: events);

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(Target, ConfigSource.Running, Ct));
		await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg", KeyedHash = true }, Ct));

		// Assert
		Assert.Empty(events.Events);
		Assert.Empty(filter.Contexts);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that the options are checked in a credential domain whose protocol skips the preflight (the Telnet-like descriptor) too: a keyed hash without a key is an argument error, and a request that is only for the transport to
	/// refuse is refused with the message of the missing transport (the rig registers no transport named for the protocol), whether it names a command or not.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OverAProtocolThatSkipsThePreflight_ChecksTheKeyAndLeavesTheRestToTheTransport()
	{
		// Arrange
		using ClientRig rig = new(transport: TransportDescriptor.ForTelnetLike());
		DeviceTarget telnet = new(ClientRig.HOST, DeviceType: "generic");

		// Act
		ArgumentException key = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.GetConfigAsync(telnet, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg", KeyedHash = true }, Ct));
		DeviceUnsupportedException withoutCommand = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(telnet, ConfigSource.Running, Ct));
		DeviceUnsupportedException withCommand = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(telnet, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg" }, Ct));

		// Assert
		Assert.Equal("key", key.ParamName);
		Assert.Equal(withCommand.Message, withoutCommand.Message);
		Assert.Equal(DeviceTransportFactoryResolver.MISSING, withCommand.Message);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that the preflight is skipped when the descriptor of the session protocol says so, whatever the kind of the protocol is: a request that the preflight would refuse (the platform has no
	/// command and the caller named none) goes on to open a connection, and the options are still checked.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheDescriptorSkipsThePreflight_ChecksOnlyTheOptionsBeforeOpening()
	{
		// Arrange
		using ClientRig rig = new(transport: TransportDescriptor.ForSshLike() with { SkipsConfigPreflight = true });

		// Act
		ArgumentException key = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg", KeyedHash = true }, Ct));
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.GetConfigAsync(Target, ConfigSource.Running, Ct));

		// Assert
		Assert.Equal("key", key.ParamName);
		Assert.NotEmpty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that the preflight runs when the descriptor does not skip it, also for a platform that accepts a login dialog: the request that can never succeed is refused before a transport is created.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheDescriptorDoesNotSkipThePreflight_RefusesBeforeOpening()
	{
		// Arrange
		using ClientRig rig = new(transport: TransportDescriptor.ForSshLike());
		DeviceTarget telnet = new(ClientRig.HOST, DeviceType: "generic");

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(telnet, ConfigSource.Running, Ct));

		// Assert
		Assert.Contains("has no built-in command", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a missing set of retrieval options is refused by the overload that takes them, and that a missing target is refused by both.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithMissingArguments_Throws()
	{
		// Arrange
		using ClientRig rig = new();

		// Act / Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.GetConfigAsync(Target, ConfigSource.Running, null!, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.GetConfigAsync(null!, ConfigSource.Running, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.GetConfigAsync(null!, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg" }, Ct));
		Assert.Empty(rig.Transports.Transports);
	}
}
