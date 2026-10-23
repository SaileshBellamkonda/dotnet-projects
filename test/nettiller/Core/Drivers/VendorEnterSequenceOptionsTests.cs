// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Tests of the Enter sequence on the options of the Junos, Linux and PAN-OS drivers: that it is the setting of <see cref="DriversBuilderExtensions.UpdateEnterSequence"/>, that it reaches the sessions the driver opens,
/// that it is validated at the assignment, and that it composes with the other setting of the same call.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorEnterSequenceOptionsTests
{
	private const string JUNOS = "juniper_junos";

	private const string PANOS = "paloalto_panos";

	private const string LINUX = "linux";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static IDriversBuilder Update(IDriversBuilder drivers, string deviceType, string? enterSequence) => deviceType switch
	{
		JUNOS => drivers.UpdateJuniperDriver(options => options.EnterSequence = enterSequence),
		PANOS => drivers.UpdatePaloAltoDriver(options => options.EnterSequence = enterSequence),
		_ => drivers.UpdateLinuxDriver(options => options.EnterSequence = enterSequence),
	};

	private ScriptedDeviceTransport Device(string deviceType) => deviceType switch
	{
		JUNOS => new JunosScript().Attach(_time),
		PANOS => new PanosScript().Attach(_time),
		_ => new LinuxShellScript().Attach(_time),
	};

	/// <summary>
	/// Verifies that the option reaches the description of the driver that the registry creates, as the characters of a name, and only for that driver.
	/// </summary>
	/// <param name="deviceType">The device type of the driver.</param>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData(PANOS)]
	[InlineData(LINUX)]
	public void Update_WithAnEnterSequence_ReachesTheDriverTheRegistryCreates(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => Update(drivers, deviceType, "CR"));

		// Act
		string[] others = [.. new[] { JUNOS, PANOS, LINUX, "cisco_ios" }.Where(type => type != deviceType)];

		// Assert
		Assert.Equal("\r", registry.Resolve(deviceType).Platform.Terminal.EnterSequence);
		Assert.All(others, type => Assert.Equal("\n", registry.Resolve(type).Platform.Terminal.EnterSequence));
	}

	/// <summary>
	/// Verifies that a session of the driver writes the sequence when it opens and after each command, and that the sequence of the connection wins.
	/// </summary>
	/// <param name="deviceType">The device type of the driver.</param>
	/// <param name="connectionSequence">The sequence of the connection, or <see langword="null"/> for none.</param>
	/// <param name="expected">The characters the session writes.</param>
	[Theory]
	[InlineData(JUNOS, null, "\r")]
	[InlineData(PANOS, null, "\r")]
	[InlineData(LINUX, null, "\r")]
	[InlineData(JUNOS, "\n", "\n")]
	[InlineData(PANOS, "\n", "\n")]
	[InlineData(LINUX, "\n", "\n")]
	public async Task Session_OfADriverWithAnEnterSequence_WritesIt(string deviceType, string? connectionSequence, string expected)
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => Update(drivers, deviceType, "CR"));
		ScriptedDeviceTransport transport = Device(deviceType);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options(deviceType, _time, driverRegistry: registry, enterSequence: connectionSequence));
		_ = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(expected, transport.Writes[0]);
		Assert.Contains("show version" + expected, transport.Writes);
	}

	/// <summary>
	/// Verifies that a value that is not valid is refused at the assignment, without quoting it, and that a name or the characters are stored as the characters.
	/// </summary>
	[Fact]
	public void EnterSequence_IsValidatedAtTheAssignment()
	{
		// Arrange
		JuniperDriverOptions junos = new();
		PaloAltoDriverOptions panos = new();
		LinuxDriverOptions linux = new();

		// Act
		ArgumentException junosFailure = Assert.Throws<ArgumentException>(() => junos.EnterSequence = "zz-secret");
		ArgumentException panosFailure = Assert.Throws<ArgumentException>(() => panos.EnterSequence = string.Empty);
		ArgumentException linuxFailure = Assert.Throws<ArgumentException>(() => linux.EnterSequence = "\r\n\r");
		junos.EnterSequence = "crlf";
		panos.EnterSequence = "\n";
		linux.EnterSequence = null;

		// Assert
		Assert.DoesNotContain("zz-secret", junosFailure.Message, StringComparison.Ordinal);
		Assert.Equal("EnterSequence", panosFailure.ParamName);
		Assert.Equal("EnterSequence", linuxFailure.ParamName);
		Assert.Equal("\r\n", junos.EnterSequence);
		Assert.Equal("\n", panos.EnterSequence);
		Assert.Null(linux.EnterSequence);
	}

	/// <summary>
	/// Verifies that a call that sets the sequence next to another option of the same driver applies both, and that a later call that leaves the sequence unset does not clear it.
	/// </summary>
	[Fact]
	public void Update_WithAnotherOptionInTheSameCall_AppliesBoth_AndALaterCallWithoutTheSequenceKeepsIt()
	{
		// Arrange
		const string COMMAND = "cat /etc/ssh/sshd_config";
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers
			.UpdateLinuxDriver(static options =>
			{
				options.RunningConfigCommand = COMMAND;
				options.EnterSequence = "LF";
			})
			.UpdateLinuxDriver(static options => options.RunningConfigCommand = COMMAND));

		// Act
		DeviceDriver driver = registry.Resolve(LINUX);

		// Assert
		Assert.Equal("\n", driver.Platform.Terminal.EnterSequence);
		Assert.Equal(COMMAND, driver.GetConfigCommand(ConfigSource.Running));
	}

	/// <summary>
	/// Verifies that the option and the generic verb are one setting, and that the later call wins in either order.
	/// </summary>
	[Fact]
	public void Update_AndTheGenericVerb_AreOneSetting_TheLaterCallWins()
	{
		// Arrange
		DeviceDriverRegistry optionLast = TestRegistries.Build(static drivers => drivers.UpdateEnterSequence(JUNOS, "LF").UpdateJuniperDriver(static options => options.EnterSequence = "CR"));
		DeviceDriverRegistry verbLast = TestRegistries.Build(static drivers => drivers.UpdateJuniperDriver(static options => options.EnterSequence = "CR").UpdateEnterSequence(JUNOS, "LF"));

		// Assert
		Assert.Equal("\r", optionLast.Resolve(JUNOS).Platform.Terminal.EnterSequence);
		Assert.Equal("\n", verbLast.Resolve(JUNOS).Platform.Terminal.EnterSequence);
	}
}
