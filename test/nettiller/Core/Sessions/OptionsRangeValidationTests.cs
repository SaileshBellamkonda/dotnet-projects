// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the public options of a session refuse a negative time (or a limit below one) when they are set, and name the property that was refused.
/// </summary>
/// <remarks>
/// A negative read timeout that is accepted at initialization only fails later, in the read that uses it: after the first configuration line, or after the
/// commit line, is already on the device.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OptionsRangeValidationTests
{
	private static readonly TimeSpan _negative = TimeSpan.FromTicks(-1);

	#region ConfigOptions

	/// <summary>
	/// Verifies that a negative configuration read timeout is refused when it is set, also through a <c>with</c> expression, and that the exception names the
	/// property.
	/// </summary>
	[Fact]
	public void ConfigOptions_ReadTimeout_WhenNegative_ThrowsNamingTheProperty()
	{
		// Arrange
		ConfigOptions valid = new() { ReadTimeout = TimeSpan.FromSeconds(5) };

		// Act
		ArgumentOutOfRangeException fromInit = Assert.Throws<ArgumentOutOfRangeException>(() => new ConfigOptions { ReadTimeout = _negative });
		ArgumentOutOfRangeException fromWith = Assert.Throws<ArgumentOutOfRangeException>(() => valid with { ReadTimeout = TimeSpan.FromSeconds(-30) });
		ArgumentOutOfRangeException infinite = Assert.Throws<ArgumentOutOfRangeException>(() => new ConfigOptions { ReadTimeout = Timeout.InfiniteTimeSpan });

		// Assert
		Assert.Equal("ReadTimeout", fromInit.ParamName);
		Assert.Equal("ReadTimeout", fromWith.ParamName);
		Assert.Equal("ReadTimeout", infinite.ParamName);
	}

	/// <summary>
	/// Verifies what stays allowed: no value (the configured default), zero (no limit), and a positive time; and that the value is read back as it was set.
	/// </summary>
	[Fact]
	public void ConfigOptions_ReadTimeout_WhenNullZeroOrPositive_IsKept()
	{
		// Act
		ConfigOptions none = new();
		ConfigOptions zero = new() { ReadTimeout = TimeSpan.Zero };
		ConfigOptions positive = new() { ReadTimeout = TimeSpan.FromMinutes(2) };
		ConfigOptions cleared = positive with { ReadTimeout = null };

		// Assert
		Assert.Null(none.ReadTimeout);
		Assert.Equal(TimeSpan.Zero, zero.ReadTimeout);
		Assert.Equal(TimeSpan.FromMinutes(2), positive.ReadTimeout);
		Assert.Null(cleared.ReadTimeout);
		Assert.Equal(positive, positive with { });
	}

	/// <summary>
	/// Verifies that the commit timeout names its property too.
	/// </summary>
	[Fact]
	public void ConfigOptions_CommitTimeout_WhenNegative_ThrowsNamingTheProperty()
	{
		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new ConfigOptions { CommitTimeout = _negative });

		// Assert
		Assert.Equal("CommitTimeout", exception.ParamName);
	}

	#endregion

	#region CommandOptions

	/// <summary>
	/// Verifies that the accessors of the command options report the property, not the local variable or the implicit <c>value</c> parameter.
	/// </summary>
	[Fact]
	public void CommandOptions_WhenARangeIsViolated_ThrowsNamingTheProperty()
	{
		// Act
		ArgumentOutOfRangeException readTimeout = Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { ReadTimeout = _negative });
		ArgumentOutOfRangeException quietPeriod = Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { QuietPeriod = _negative });
		ArgumentOutOfRangeException limit = Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { MaxBufferedOutputLength = 0 });

		// Assert
		Assert.Equal("ReadTimeout", readTimeout.ParamName);
		Assert.Equal("QuietPeriod", quietPeriod.ParamName);
		Assert.Equal("MaxBufferedOutputLength", limit.ParamName);
	}

	#endregion

	#region DeviceConnectionOptions

	/// <summary>
	/// Verifies that the accessors of the connection options report the property they refused.
	/// </summary>
	[Fact]
	public void DeviceConnectionOptions_WhenARangeIsViolated_ThrowsNamingTheProperty()
	{
		// Act
		ArgumentOutOfRangeException readTimeout = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), ReadTimeout = _negative });
		ArgumentOutOfRangeException configReadTimeout = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), ConfigReadTimeout = _negative });
		ArgumentOutOfRangeException readTimeoutOverride = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), ReadTimeoutOverride = _negative });
		ArgumentOutOfRangeException limit = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), MaxBufferedOutputLength = 0 });

		// Assert
		Assert.Equal("ReadTimeout", readTimeout.ParamName);
		Assert.Equal("ConfigReadTimeout", configReadTimeout.ParamName);
		Assert.Equal("ReadTimeoutOverride", readTimeoutOverride.ParamName);
		Assert.Equal("MaxBufferedOutputLength", limit.ParamName);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> line separator is refused when it is assigned, not at the first read.
	/// </summary>
	[Fact]
	public void DeviceConnectionOptions_OutputNewLine_WhenNull_ThrowsNamingTheProperty()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), OutputNewLine = null! });

		// Assert
		Assert.Equal("OutputNewLine", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a line separator without a line feed is refused when it is assigned, with a message that says why: the session finds the prompt by the line feed, so every command read to the prompt would time out.
	/// </summary>
	/// <param name="separator">The separator.</param>
	[Theory]
	[InlineData("\r")]
	[InlineData("|")]
	[InlineData("")]
	public void DeviceConnectionOptions_OutputNewLine_WithoutALineFeed_ThrowsAndSaysWhy(string separator)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), OutputNewLine = separator });

		// Assert
		Assert.Equal("OutputNewLine", exception.ParamName);
		Assert.Contains("line feed", exception.Message, StringComparison.Ordinal);
		Assert.Contains("prompt", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line separator that holds a line feed is kept, and that a command read to the prompt gets its reply with it.
	/// </summary>
	/// <param name="separator">The separator.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	[InlineData("|\n")]
	public async Task DeviceConnectionOptions_OutputNewLine_WithALineFeed_ReadsACommandToThePrompt(string separator)
	{
		// Arrange
		ManualTimeProvider time = new();
		CiscoIosScript script = new(startPrivileged: true);
		script.ShowOutputs["show key"] = ["line-one", "line-two"];
		ScriptedDeviceTransport transport = script.Attach(time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			OutputNewLine = separator,
			TimeProvider = time,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
		};

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
		CommandResult result = await session.SendCommandAsync("show key", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Contains($"line-one{separator}line-two", result.Output, StringComparison.Ordinal);
	}

	#endregion
}
