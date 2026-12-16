// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DeviceSessionConfigTests
{
	#region Error pattern

	/// <summary>
	/// Verifies that a rejected command raises a configuration exception with the command, the matched text, and the output.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheErrorPatternMatches_ThrowsDeviceConfigException()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface Gi0/1", "bogus command", "shutdown"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("% Invalid input detected at '^' marker.", exception.MatchedError);
		Assert.NotNull(exception.Output);
		Assert.Contains("% Invalid input detected", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.Equal(["interface Gi0/1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that after an error the session leaves configuration mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAnError_LeavesConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that the session stays in configuration mode after an error when the caller asked not to exit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAnErrorWithExitDisabled_StaysInConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command"], new ConfigOptions { ErrorPattern = ERROR_PATTERN, ExitConfigMode = false }, Ct));

		// Assert
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies error detection on the quiet-period path (no echo verification).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutEchoVerification_StillDetectsErrors()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["hostname ok", "bogus command"], new ConfigOptions { ErrorPattern = ERROR_PATTERN, VerifyCommandEcho = false }, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal(["hostname ok"], device.AppliedConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies the explicit opt-out (ConfigOptions.ErrorPattern is null by default, which asks for the driver's own
	/// DefaultErrorPattern; an explicit empty string is the only way to turn detection off, the same precedent as EchoBypassPattern).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithEmptyErrorPattern_ReturnsTheDeviceOutput()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		ConfigResult result = await session.SendConfigAsync(["bogus command"], new ConfigOptions { ErrorPattern = string.Empty }, Ct);

		// Assert
		Assert.Contains("% Invalid input detected", result.Output, StringComparison.Ordinal);
		Assert.False(result.ErrorDetected);
	}

	/// <summary>
	/// Verifies the default-on behavior: a null ConfigOptions (the default) detects a rejected line through the driver's
	/// own DefaultErrorPattern, with no ErrorPattern of the caller's own.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithDefaultOptions_UsesTheDriverDefaultErrorPatternAndThrows()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["hostname edge01", "bogus command"], null, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(["hostname edge01"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies the default-on behavior at the <see cref="INetTillerClient"/> and <see cref="DeviceSession.SendConfigAsync"/>
	/// choke point when the caller passes an explicit <see cref="ConfigOptions"/> that simply does not set ErrorPattern (as against
	/// null options), so the same resolution applies either way.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigOptionsThatOmitErrorPattern_UsesTheDriverDefaultAndThrows()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command"], new ConfigOptions { StripPrompt = true }, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
	}

	/// <summary>
	/// Verifies that the driver's default error pattern is exposed, and that it matches Cisco IOS's own rejection text
	/// instead of being empty.
	/// </summary>
	[Fact]
	public async Task DefaultConfigErrorPattern_ForIos_MatchesTheDeviceRejectionText()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		string pattern = session.Driver.DefaultErrorPattern;

		// Assert
		Assert.NotEmpty(pattern);
		Assert.Matches(pattern, "% Invalid input detected at '^' marker.");
		Assert.DoesNotMatch(pattern, "%LINK-3-UPDOWN: Interface Gi0/1, changed state to up");
	}

	#endregion
}
