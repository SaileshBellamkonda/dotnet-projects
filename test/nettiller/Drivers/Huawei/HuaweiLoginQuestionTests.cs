// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of what the Huawei drivers do when a device asks a question after an SSH login and before its first prompt: nothing is written.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiLoginQuestionTests
{
	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a yes-or-no question on the screen after the login fails the open on the read timeout, and that not one byte is written to it.
	/// </summary>
	/// <param name="deviceType">The device type that is opened.</param>
	/// <param name="question">The question the device prints.</param>
	[Theory]
	[InlineData("huawei", "\r\nInfo: A sample notice is waiting. Read it? [Y/N]:")]
	[InlineData("huawei", "\r\nWarning: The banner is out of date. Draw it again? [y/n]:")]
	[InlineData("huawei", "\r\nContinue? [y/n]:")]
	[InlineData("huawei", "\r\nContinue? [Y/N]")]
	[InlineData("huawei_vrpv8", "\r\nInfo: A sample notice is waiting. Read it? [Y/N]:")]
	[InlineData("huawei_vrpv8", "\r\nContinue? [y/n]:")]
	public async Task OpenAsync_WhenTheDeviceAsksAQuestion_WritesNothingAndTimesOut(string deviceType, string question)
	{
		// Arrange
		ScriptedDeviceTransport transport = Asking(question);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Empty(transport.Writes);
	}

	/// <summary>
	/// Verifies that a request for a new password fails the login as an expired password, and nothing is written.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithARequestForANewPassword_WritesNothingAndFailsTheLogin()
	{
		// Arrange
		ScriptedDeviceTransport transport = Asking("\r\nEnter a new password:");

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => open);
		Assert.Empty(transport.Writes);
	}

	// The device prints the question and nothing more, whatever is written.
	private ScriptedDeviceTransport Asking(string question)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "<HUAWEI>").Emit(question);
		transport.Responder = static _ => [];
		return transport;
	}
}
