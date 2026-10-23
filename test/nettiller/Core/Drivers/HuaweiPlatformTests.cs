// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the platform description of Huawei VRP and VRPv8 promises that need the internals of the core: the save and the check of the configuration mode without a quiet period, the prompt that ends a read,
/// and the request that is refused before a connection.
/// </summary>
/// <remarks>
/// The device is the Huawei script with the platform description of the product. Time is virtual: a wait for a quiet period shows as elapsed time, a prompt that ends the reply shows as none. The other tests of the platform
/// description are in the test project of the driver package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiPlatformTests
{
	private const string LINE_OK = "description uplink";

	private const string LINE_BAD = "bogus-command";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(HuaweiScript Device, ScriptedDeviceTransport Transport, DeviceSession Session)> OpenAsync(string deviceType)
	{
		HuaweiScript device = new(vrpv8: deviceType == "huawei_vrpv8");
		device.ShowOutputs["display version"] = ["VRP software"];
		device.RejectedConfig.Add(LINE_BAD);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		return (device, transport, session);
	}

	#region No quiet reads and exact prompts

	/// <summary>
	/// Verifies that a save and its question need no quiet period: the answer is typed when the question is complete and the reply ends at the prompt.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public async Task SaveConfigAsync_OnHuawei_NeedsNoQuietPeriod(string deviceType)
	{
		// Arrange
		(_, _, DeviceSession session) = await OpenAsync(deviceType);
		await using DeviceSession opened = session;
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that output that is cut right after a bracket is not taken for a prompt, even when the real prompt comes later than the settle time of a mode check, because the prompt pattern anchors both
	/// the opening and the closing character of the line.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public async Task IsInConfigModeAsync_OnHuaweiWhenAChunkEndsWithABracket_WaitsForThePrompt(string deviceType)
	{
		// Arrange
		(HuaweiScript device, ScriptedDeviceTransport transport, DeviceSession session) = await OpenAsync(deviceType);
		await using DeviceSession opened = session;
		_ = await session.EnterConfigModeAsync(null, Ct);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data => data == "\n"
			? [new ScriptChunk("\r\nTotal [3]"), new ScriptChunk("\r\n" + device.Prompt, TimeSpan.FromMilliseconds(500))]
			: inner?.Invoke(data);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
	}

	/// <summary>
	/// Verifies that the system view of a hot-standby pair is configuration mode: the marker of the pair in front of the bracket does not hide it.
	/// </summary>
	/// <param name="prefix">The marker of the pair.</param>
	[Theory]
	[InlineData("HRP_M")]
	[InlineData("HRP_S")]
	public async Task IsInConfigModeAsync_OnHuaweiInTheSystemViewOfAHotStandbyPair_ReturnsTrue(string prefix)
	{
		// Arrange
		HuaweiScript device = new("USG") { HaPrefix = prefix };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		_ = await session.EnterConfigModeAsync(null, Ct);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
	}

	#endregion

	#region Requests refused before a connection

	/// <summary>
	/// Verifies that a save without lines is allowed on VRPv8, where the platform has a save: the request is refused only when something would be lost.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_OnVrpv8WithNoLines_SaveOnlyIsAllowed()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("huawei_vrpv8");
		ConfigOptions saveOnly = new() { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true };

		// Act
		Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "huawei_vrpv8", [], saveOnly));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a commit without lines is refused on VRPv8: the candidate belongs to the session, so a new session has nothing to commit.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_OnVrpv8WithNoLines_CommitOnlyIsRefused()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("huawei_vrpv8");
		ConfigOptions commitOnly = new() { CommitAfter = true };

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "huawei_vrpv8", [], commitOnly));

		// Assert
		Assert.Contains("commits nothing", failure.Message, StringComparison.Ordinal);
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that staying in the system view is refused on VRPv8 when nothing commits: the session that ends the call would drop the lines.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_OnVrpv8StayingInTheView_IsRefused()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("huawei_vrpv8");
		ConfigOptions staging = new() { ExitConfigMode = false };

		// Act
		DeviceConfigException failure = Assert.Throws<DeviceConfigException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "huawei_vrpv8", [LINE_OK], staging));

		// Assert
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that VRP, whose lines take effect as they are typed, refuses nothing but a commit it does not have.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_OnVrpWithLinesAndNoCommit_IsAllowed()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("huawei");

		// Act
		Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "huawei", [LINE_OK], new ConfigOptions()));

		// Assert
		Assert.Null(failure);
	}

	#endregion
}
