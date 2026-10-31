// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of the failures of the Huawei session that need nothing of the internals of the core: a paging command that is not echoed, a prefix that is no hot-standby prefix, a system view that is refused, and the Telnet device
/// types that are not registered.
/// </summary>
/// <remarks>
/// The replies of the device are the scripted ones (<see cref="HuaweiScript"/>) with the text under test put in their place, with its echo and the prompt, so a failure is a verdict on
/// the text and never a read timeout of the harness.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiSessionFailureTests
{
	private const string USER_PROMPT = "<HUAWEI>";

	private const string PAGING = "screen-length 0 temporary";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Paging

	/// <summary>
	/// Verifies that a paging command that is not echoed, whether the device stays silent or prints only its prompt, fails the open on the read timeout after about twenty seconds.
	/// </summary>
	/// <param name="reply">What the device prints in answer.</param>
	[Theory]
	[InlineData("")]
	[InlineData(USER_PROMPT)]
	public async Task OpenAsync_WhenThePagingCommandIsNotEchoed_ThrowsDeviceReadTimeoutException(string reply)
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(PAGING + "\n", reply);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.True(exception.IsRetriable);
		Assert.InRange(_time.Elapsed, TimeSpan.FromSeconds(19), TimeSpan.FromSeconds(24));
	}

	#endregion

	#region Prompt shapes

	/// <summary>
	/// Verifies that a prefix other than the two hot-standby ones, or the right prefix in lower case, is not part of a prompt: the open fails on the read timeout.
	/// </summary>
	/// <param name="prompt">The prompt the device prints.</param>
	[Theory]
	[InlineData("HRP_X<HUAWEI>")]
	[InlineData("hrp_m<HUAWEI>")]
	public async Task OpenAsync_WithAPrefixThatIsNotAHotStandbyPrefix_ThrowsDeviceReadTimeoutException(string prompt)
	{
		// Arrange
		ScriptedDeviceTransport transport = AttachWithPrompt(new HuaweiScript(), prompt);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
	}

	#endregion

	#region System view

	/// <summary>
	/// Verifies that a system view that the device refuses is a failed mode change to the configuration mode: it is not retriable and leaves the state of the device unknown.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheSystemViewIsRefused_ThrowsDeviceModeException()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		transport.On("system-view\n", "system-view\r\nError: Unrecognized command found at '^' position.\r\n" + USER_PROMPT);

		// Act
		Task<string> enter = session.EnterConfigModeAsync(null, Ct);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => enter);
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.False(device.InSystemView);
	}

	#endregion

	#region Device types

	/// <summary>
	/// Verifies that the Telnet forms of the VRP and VRPv8 device types are not registered: they are unsupported device types that are not retriable and leave the device untouched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("huawei_vrp_telnet")]
	[InlineData("huawei_vrpv8_telnet")]
	public void Resolve_WithAnUnregisteredHuaweiTelnetDeviceType_ThrowsDeviceUnsupportedException(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve(deviceType));

		// Assert
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}

	#endregion

	/// <summary>Plays a device whose user-view prompt is the given text everywhere the scripted device prints its own.</summary>
	/// <param name="device">The scripted device.</param>
	/// <param name="prompt">The prompt to print.</param>
	/// <returns>The transport.</returns>
	private ScriptedDeviceTransport AttachWithPrompt(HuaweiScript device, string prompt)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		string first = transport.ReadAvailable();
		ReplaceInReplies(transport, USER_PROMPT, prompt);
		transport.Emit(first.Replace(USER_PROMPT, prompt, StringComparison.Ordinal));
		return transport;
	}

	/// <summary>Makes the device print different text in place of a text it would print.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="original">The text to replace.</param>
	/// <param name="replacement">The text to print instead.</param>
	private static void ReplaceInReplies(ScriptedDeviceTransport transport, string original, string replacement)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => scripted(data)?.Select(chunk => chunk with { Text = chunk.Text.Replace(original, replacement, StringComparison.Ordinal) }).ToList();
	}
}
