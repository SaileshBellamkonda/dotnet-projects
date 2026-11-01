// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of the one setting of the Linux driver, the command that reads the configuration of the host: what the driver answers for each source, the validation of the value at the assignment (on the driver and on the options that the update verb hands out), the trimming, and the
/// text of the errors, which never quotes the value.
/// </summary>
/// <remarks>
/// The driver is internal to the package and the tests reach it through the internals the package grants to this project.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxConfigCommandTests
{
	private const string SSHD_CONFIG_COMMAND = "cat /etc/ssh/sshd_config";

	private const string BLANK_MESSAGE = "The running configuration command must not be blank; use null when there is none. (Parameter 'value')";

	private const string CONTROL_MESSAGE = "The running configuration command must be a single line without control characters (line breaks, tabs, escape sequences). (Parameter 'value')";

	/// <summary>
	/// Verifies that without a configured command no configuration source can be displayed, and that the property reads <see langword="null"/>.
	/// </summary>
	/// <param name="source">The configuration source.</param>
	[Theory]
	[InlineData(ConfigSource.Running)]
	[InlineData(ConfigSource.Startup)]
	public void GetConfigCommand_WithoutRunningConfigCommand_IsUnsupported(ConfigSource source)
	{
		// Arrange
		LinuxDriver driver = new();

		// Act
		string? command = driver.GetConfigCommand(source);

		// Assert
		Assert.Null(driver.RunningConfigCommand);
		Assert.Null(command);
	}

	/// <summary>
	/// Verifies that a configured command is the running configuration and nothing else.
	/// </summary>
	[Fact]
	public void GetConfigCommand_WithRunningConfigCommand_ReturnsItForRunningOnly()
	{
		// Arrange
		LinuxDriver driver = new() { RunningConfigCommand = SSHD_CONFIG_COMMAND };

		// Act
		string? running = driver.GetConfigCommand(ConfigSource.Running);
		string? startup = driver.GetConfigCommand(ConfigSource.Startup);

		// Assert
		Assert.Equal(SSHD_CONFIG_COMMAND, running);
		Assert.Null(startup);
	}

	/// <summary>
	/// Verifies that the driver describes the Linux platform: its descriptor is the one of the package and carries the name <c>linux</c>.
	/// </summary>
	[Fact]
	public void Descriptor_OfTheDriver_IsTheLinuxPlatform()
	{
		// Act
		LinuxDriver driver = new();
		PlatformDescriptor described = Assert.IsType<PlatformDescriptor>(typeof(DeviceDriver).GetProperty("Descriptor", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(driver));

		// Assert
		Assert.Same(LinuxPlatform.Descriptor, described);
		Assert.Equal("linux", described.Name);
	}

	/// <summary>
	/// Verifies that surrounding blanks are removed at assignment, on the driver and on the options, and that a blank inside the command stays.
	/// </summary>
	/// <param name="value">The assigned value.</param>
	/// <param name="expected">The value that is held.</param>
	[Theory]
	[InlineData("  cat /etc/ssh/sshd_config ", "cat /etc/ssh/sshd_config")]
	[InlineData("cat /etc/ssh/sshd_config", "cat /etc/ssh/sshd_config")]
	[InlineData(" x", "x")]
	[InlineData("x ", "x")]
	[InlineData("x", "x")]
	[InlineData("cat   /etc/hostname", "cat   /etc/hostname")]
	[InlineData("cat /etc/hosts\u00a0", "cat /etc/hosts")]
	[InlineData("echo \u00e9\u4e2d", "echo \u00e9\u4e2d")]
	public void RunningConfigCommand_WithBlanksAtTheEnds_IsTrimmed(string value, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		LinuxDriver driver = new() { RunningConfigCommand = value };
		LinuxDriverOptions options = new() { RunningConfigCommand = value };

		// Assert
		Assert.Equal(expected, driver.RunningConfigCommand);
		Assert.Equal(expected, driver.GetConfigCommand(ConfigSource.Running));
		Assert.Equal(expected, options.RunningConfigCommand);
	}

	/// <summary>
	/// Verifies that a blank, multi-line, or control-character command is refused at assignment on the driver and on the options, with an argument exception that names the value parameter, and that the message never quotes the command: the blank one gets the message of the blank
	/// command, the others the message of the control characters.
	/// </summary>
	/// <param name="value">The refused value.</param>
	/// <param name="blank">Whether the message is the one of the blank command.</param>
	[Theory]
	[InlineData("", true)]
	[InlineData("   ", true)]
	[InlineData(" \t ", true)]
	[InlineData("\u00a0", true)]
	[InlineData("cat /etc/hostname\nrm -rf /tmp/x", false)]
	[InlineData("cat /etc/hostname\r\nrm -rf /tmp/x", false)]
	[InlineData("cat /etc/hostname\rrm -rf /tmp/x", false)]
	[InlineData("cat\t/etc/hostname", false)]
	[InlineData("cat /etc/hostname\u001b[2J", false)]
	[InlineData("cat /etc/hostname\0", false)]
	[InlineData("cat /etc/hostname\u007f", false)]
	[InlineData("cat /etc/hostname\u0085", false)]
	[InlineData("\u0007cat /etc/hostname", false)]
	public void RunningConfigCommand_WithInvalidValue_ThrowsWithoutQuotingIt(string value, bool blank)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(value);
		string expected = blank ? BLANK_MESSAGE : CONTROL_MESSAGE;

		// Act
		ArgumentException onDriver = Assert.Throws<ArgumentException>(() => new LinuxDriver { RunningConfigCommand = value });
		ArgumentException onOptions = Assert.Throws<ArgumentException>(() => new LinuxDriverOptions { RunningConfigCommand = value });
		ArgumentException onValidation = Assert.Throws<ArgumentException>(() => LinuxDriver.ValidateConfigCommand(value));

		// Assert
		Assert.All([onDriver, onOptions, onValidation], exception =>
		{
			Assert.Equal("value", exception.ParamName);
			Assert.Equal(expected, exception.Message);
			Assert.DoesNotContain("hostname", exception.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("rm -rf", exception.Message, StringComparison.Ordinal);
		});
	}

	/// <summary>
	/// Verifies that a refused assignment changes nothing: the options hold the value they held before, and a second valid assignment is taken.
	/// </summary>
	[Fact]
	public void RunningConfigCommand_OnTheOptions_KeepsTheOldValueWhenTheAssignmentIsRefused()
	{
		// Arrange
		LinuxDriverOptions options = new() { RunningConfigCommand = SSHD_CONFIG_COMMAND };

		// Act
		_ = Assert.Throws<ArgumentException>(() => options.RunningConfigCommand = "cat\t/x");
		string? afterRefusal = options.RunningConfigCommand;
		options.RunningConfigCommand = "uname -a";

		// Assert
		Assert.Equal(SSHD_CONFIG_COMMAND, afterRefusal);
		Assert.Equal("uname -a", options.RunningConfigCommand);
	}

	/// <summary>
	/// Verifies that the options start without a command and that assigning <see langword="null"/> takes a command away again, on the options and on the driver.
	/// </summary>
	[Fact]
	public void RunningConfigCommand_StartsNullAndNullTakesTheCommandAway()
	{
		// Arrange
		LinuxDriverOptions fresh = new();
		LinuxDriverOptions cleared = new() { RunningConfigCommand = SSHD_CONFIG_COMMAND };
		cleared.RunningConfigCommand = null;
		LinuxDriver driver = new() { RunningConfigCommand = null };

		// Assert
		Assert.Null(fresh.RunningConfigCommand);
		Assert.Null(cleared.RunningConfigCommand);
		Assert.Null(driver.RunningConfigCommand);
		Assert.Null(LinuxDriver.ValidateConfigCommand(null));
	}

	/// <summary>
	/// Verifies that the check returns the trimmed command and that a valid command is not changed in the middle.
	/// </summary>
	[Fact]
	public void ValidateConfigCommand_WithAValidCommand_ReturnsTheTrimmedCommand()
	{
		// Act
		string? padded = LinuxDriver.ValidateConfigCommand("  cat  /etc/hosts  ");
		string? plain = LinuxDriver.ValidateConfigCommand("cat /etc/hosts");

		// Assert
		Assert.Equal("cat  /etc/hosts", padded);
		Assert.Equal("cat /etc/hosts", plain);
	}

	/// <summary>
	/// Verifies that a configured driver factory registered through the update verb serves the key in any case, creates a new driver for every session, keeps the command in each of them, and leaves the other keys without a command.
	/// </summary>
	[Fact]
	public void Registry_WithAConfiguredLinuxDriver_ServesTheKeyWithFreshInstancesThatCarryTheCommand()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND));
		DeviceDriverRegistry plain = TestRegistries.Build(static _ => { });

		// Act
		LinuxDriver linux = Assert.IsType<LinuxDriver>(registry.Resolve("linux"));
		LinuxDriver again = Assert.IsType<LinuxDriver>(registry.Resolve("linux"));
		LinuxDriver linuxUpper = Assert.IsType<LinuxDriver>(registry.Resolve("LINUX"));

		// Assert
		Assert.Equal(SSHD_CONFIG_COMMAND, linux.RunningConfigCommand);
		Assert.Equal(SSHD_CONFIG_COMMAND, again.RunningConfigCommand);
		Assert.Equal(SSHD_CONFIG_COMMAND, linuxUpper.RunningConfigCommand);
		Assert.NotSame(linux, again);
		Assert.False(registry.IsSupported("linux_telnet"));
		Assert.Null(Assert.IsType<LinuxDriver>(plain.Resolve("linux")).RunningConfigCommand);
	}
}
