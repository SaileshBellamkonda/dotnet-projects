// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests how the client delivers the refusal of a request that can never succeed: <see cref="INetTillerDeviceClient"/> promises that every operation throws it from the call itself, before a task is returned,
/// so that a caller has one pattern to handle it with. The operations that are <c>async</c> methods used to deliver it in a faulted task instead.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientRefusalDeliveryTests
{
	private const string DEVICE_TYPE = "candidate_test";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget UnknownType => new(ClientRig.HOST, DeviceType: "no_such_device");

	private static ClientRig NewRig(ManualTimeProvider time) =>
		new(
			static options => options.DeviceType = DEVICE_TYPE,
			registry: DescriptorDriver.RegistryOf(CandidateDescriptors.Base()),
			sessions: new FakeDeviceSessionFactory(_ => new CandidateDevice(time).Attach()),
			eventLog: new EventLog(),
			time: time);

	// Starts the call and reports what the call itself threw; a call that returned a task is awaited, so a fault in it is observed.
	private static async Task<Exception?> ThrownByTheCallAsync(Func<Task> call)
	{
		Task? returned = null;
		Exception? thrown = Record.Exception(() =>
		{
			returned = call();
		});
		if (returned is not null)
		{
			_ = await Record.ExceptionAsync(() => returned).ConfigureAwait(false);
		}

		return thrown;
	}

	/// <summary>
	/// Verifies that a batch of commands for an unknown device type is refused by the call itself.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithAnUnknownDeviceType_ThrowsFromTheCall()
	{
		// Arrange
		using ClientRig rig = NewRig(new ManualTimeProvider());

		// Act
		Exception? thrown = await ThrownByTheCallAsync(() => rig.Client.SendCommandsAsync(UnknownType, ["show version"], cancellationToken: Ct));

		// Assert
		Assert.IsType<DeviceUnsupportedException>(thrown);
	}

	/// <summary>
	/// Verifies that a batch with a command that is not one line of printable text is refused by the call itself.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithACommandThatIsNotOneLine_ThrowsFromTheCall()
	{
		// Arrange
		using ClientRig rig = NewRig(new ManualTimeProvider());

		// Act
		Exception? thrown = await ThrownByTheCallAsync(() => rig.Client.SendCommandsAsync(ClientRig.Target, ["show version\nreload"], cancellationToken: Ct));

		// Assert
		Assert.IsAssignableFrom<ArgumentException>(thrown);
	}

	/// <summary>
	/// Verifies that a missing target or batch is refused by the call itself.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithoutATargetOrBatch_ThrowsFromTheCall()
	{
		// Arrange
		using ClientRig rig = NewRig(new ManualTimeProvider());

		// Act
		Exception? withoutTarget = await ThrownByTheCallAsync(() => rig.Client.SendCommandsAsync(null!, ["show version"], cancellationToken: Ct));
		Exception? withoutBatch = await ThrownByTheCallAsync(() => rig.Client.SendCommandsAsync(ClientRig.Target, null!, cancellationToken: Ct));

		// Assert
		Assert.IsType<ArgumentNullException>(withoutTarget);
		Assert.IsType<ArgumentNullException>(withoutBatch);
	}

	/// <summary>
	/// Verifies that a probe of an unknown device type is refused by the call itself, and that a missing target is too.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAnUnknownDeviceTypeOrNoTarget_ThrowsFromTheCall()
	{
		// Arrange
		using ClientRig rig = NewRig(new ManualTimeProvider());

		// Act
		Exception? unknownType = await ThrownByTheCallAsync(() => rig.Client.TestConnectionAsync(UnknownType, Ct));
		Exception? withoutTarget = await ThrownByTheCallAsync(() => rig.Client.TestConnectionAsync(null!, Ct));

		// Assert
		Assert.IsType<DeviceUnsupportedException>(unknownType);
		Assert.IsType<ArgumentNullException>(withoutTarget);
	}

	/// <summary>
	/// Verifies that a configuration read of an unknown device type is refused by the call itself, in both overloads, and that a missing target is too.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAnUnknownDeviceTypeOrNoTarget_ThrowsFromTheCall()
	{
		// Arrange
		using ClientRig rig = NewRig(new ManualTimeProvider());

		// Act
		Exception? unknownType = await ThrownByTheCallAsync(() => rig.Client.GetConfigAsync(UnknownType, ConfigSource.Running, Ct));
		Exception? unknownTypeWithOptions = await ThrownByTheCallAsync(() => rig.Client.GetConfigAsync(UnknownType, ConfigSource.Running, new ConfigRetrievalOptions(), Ct));
		Exception? withoutTarget = await ThrownByTheCallAsync(() => rig.Client.GetConfigAsync(null!, ConfigSource.Running, Ct));

		// Assert
		Assert.IsType<DeviceUnsupportedException>(unknownType);
		Assert.IsType<DeviceUnsupportedException>(unknownTypeWithOptions);
		Assert.IsType<ArgumentNullException>(withoutTarget);
	}
}
