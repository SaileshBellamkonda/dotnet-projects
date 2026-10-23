// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Transcript tests of the commit-phase failure semantics of every commit-capable driver: once the commit line is written, a device
/// that stops answering leaves the outcome unknown (<see cref="DeviceCommitOutcomeUnknownException"/>, never retried blindly), while
/// failures before anything is sent stay plain read timeouts, and the wait is configurable.
/// </summary>
/// <remarks>
/// Each scripted device is given a rule that echoes the commit command and then says nothing, which is what a commit that hangs on the
/// device looks like from the channel. Time is fake, so the two-minute default costs nothing.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitOutcomeUnknownTests
{
	private const string COMMENT = "chg-4711";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Hung commit

	/// <summary>
	/// Verifies that a commit that never completes throws the unknown-outcome exception after the default wait, without device
	/// output or the comment in the message, with the read timeout as the inner exception, and that the device never recorded a commit.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task CommitAsync_WhenTheCommitNeverCompletes_ThrowsCommitOutcomeUnknownAfterTheDefaultWait(string deviceType)
	{
		// Arrange
		(ScriptedDeviceTransport transport, Func<IReadOnlyList<string>> commits) = AttachDevice(deviceType);
		HangCommit(transport);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(CommentFor(deviceType), Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.True(waited >= TimeSpan.FromSeconds(120) && waited < TimeSpan.FromSeconds(135), $"Waited {waited}.");
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
		Assert.DoesNotContain(COMMENT, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("RP/0", failure.Message, StringComparison.Ordinal);
		Assert.Contains("may or may not have been applied", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Verify the device configuration", failure.Message, StringComparison.Ordinal);
		Assert.Empty(commits());
		Assert.False(typeof(DeviceReadException).IsAssignableFrom(failure.GetType()));
	}

	/// <summary>
	/// Verifies that a device that floods the channel after the commit line (more than the output limit) leaves the outcome unknown like any other read
	/// failure at that point: the commit line is written, so the exception is <see cref="DeviceCommitOutcomeUnknownException"/> (not confirmed), the limit failure
	/// is its inner exception, the message names the reason instead of a failed channel, and none of the flood is quoted.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task CommitAsync_WhenTheDeviceFloodsAfterTheCommitLine_ThrowsCommitOutcomeUnknownNamingTheLimit(string deviceType)
	{
		// Arrange
		(ScriptedDeviceTransport transport, Func<IReadOnlyList<string>> commits) = AttachDevice(deviceType);
		transport.OnRegex("^commit.*", static match => [new ScriptChunk(match.Value + "\r\n" + "flood-marker" + new string('x', 3000))]);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = deviceType,
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = 1000,
		};
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(CommentFor(deviceType), Ct));

		// Assert
		Assert.False(failure.CommitConfirmed);
		DeviceOutputLimitExceededException inner = Assert.IsType<DeviceOutputLimitExceededException>(failure.InnerException);
		Assert.Equal(1000, inner.Limit);
		Assert.Contains("more output than the session may buffer", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("channel failed", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("flood-marker", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(COMMENT, failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.PartialOutput);
		Assert.Empty(commits());
	}

	/// <summary>
	/// Verifies that the commit timeout of the session call bounds the wait on every commit-capable driver.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task CommitAsync_WithACommitTimeout_WaitsExactlyThatLong(string deviceType)
	{
		// Arrange
		(ScriptedDeviceTransport transport, _) = AttachDevice(deviceType);
		HangCommit(transport);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, TimeSpan.FromSeconds(45), Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.True(waited >= TimeSpan.FromSeconds(45) && waited < TimeSpan.FromSeconds(60), $"Waited {waited}.");
	}

	/// <summary>
	/// Verifies that a longer commit timeout lets a slow commit succeed where the default wait would give up (the PAN-OS commit
	/// job is the slow case): the timeout reaches the base commit path that <see cref="ConfigOptions.CommitAfter"/> uses.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACommitTimeoutLongerThanTheJob_Succeeds()
	{
		// Arrange
		PanosScript device = new() { CommitDuration = TimeSpan.FromMinutes(5) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(
			["set deviceconfig system hostname fw1"],
			new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromMinutes(10) },
			Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that a commit requested through <see cref="ConfigOptions.CommitAfter"/> honors <see cref="ConfigOptions.CommitTimeout"/>
	/// and fails with the unknown-outcome exception when it elapses, on every commit-capable driver.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	/// <param name="line">A configuration line the scripted device accepts.</param>
	[Theory]
	[InlineData("cisco_xr", "description uplink")]
	[InlineData("juniper_junos", "set system ntp server 10.0.0.1")]
	[InlineData("paloalto_panos", "set deviceconfig system hostname fw1")]
	[InlineData("vyos", "set system time-zone UTC")]
	[InlineData("huawei_vrpv8", "description uplink")]
	[InlineData("nokia_srl", "set / interface ethernet-1/1 admin-state disable")]
	public async Task SendConfigAsync_WithCommitAfterAndAHungCommit_ThrowsCommitOutcomeUnknownWithinTheCommitTimeout(string deviceType, string line)
	{
		// Arrange
		(ScriptedDeviceTransport transport, Func<IReadOnlyList<string>> commits) = AttachDevice(deviceType);
		HangCommit(transport);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync([line], new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(30) }, Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.True(waited >= TimeSpan.FromSeconds(30) && waited < TimeSpan.FromSeconds(60), $"Waited {waited}.");
		Assert.Empty(commits());
	}

	/// <summary>
	/// Verifies that a channel that closes while the commit is in flight is an unknown outcome too, not a plain read failure.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task CommitAsync_WhenTheChannelClosesDuringTheCommit_ThrowsCommitOutcomeUnknown(string deviceType)
	{
		// Arrange
		(ScriptedDeviceTransport transport, _) = AttachDevice(deviceType);
		transport.OnRegex("^commit.*", match =>
		{
			transport.Close();
			return [new ScriptChunk(match.Value + "\r\n")];
		});
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, Ct));

		// Assert
		DeviceReadException inner = Assert.IsType<DeviceReadException>(failure.InnerException);
		Assert.Contains("closed", inner.Message, StringComparison.Ordinal);
		Assert.Contains("channel failed", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a PAN-OS commit job whose progress bar reaches 100% but whose result never arrives is an unknown outcome.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnPanosWhenTheJobResultNeverArrives_ThrowsCommitOutcomeUnknown()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.OnRegex("^commit.*", match => [new ScriptChunk(match.Value + "\r\n\r\nCommit job enqueued with jobid 7\r\n[..........] 100%\r\n")]);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, TimeSpan.FromSeconds(20), Ct));

		// Assert
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a PAN-OS commit whose job finished but whose session cannot leave configuration mode is an unknown outcome, not a
	/// rejected configuration: the result could not be verified, and a rejection would invite a rollback or a retry.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnPanosWhenConfigurationModeCannotBeLeft_ThrowsCommitOutcomeUnknown()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// After the commit the device answers the exit but stays in configuration mode.
		transport.On("exit\n", "exit\r\n>\r\n[edit]\r\nadmin@PA-VM# ");

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.IsType<DeviceModeException>(failure.InnerException);
		Assert.Contains("leaving configuration mode afterwards failed", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that an XR commit that asks a question (large configuration) and then goes silent after the answer is an unknown outcome.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnXrWhenTheDeviceGoesSilentAfterAConfirmation_ThrowsCommitOutcomeUnknown()
	{
		// Arrange
		XrScript device = new() { RequireLargeConfigConfirmation = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("y\n", "y\r\n");
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, TimeSpan.FromSeconds(15), Ct));

		// Assert
		Assert.Contains("y\n", transport.Writes);
		Assert.Empty(device.Commits);
	}

	#endregion

	#region No side effects yet

	/// <summary>
	/// Verifies that a timeout while entering configuration mode, before the commit line is written, stays a plain (retriable) read
	/// timeout: nothing was sent, so nothing is unknown.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	/// <param name="entryCommand">The command that enters configuration mode.</param>
	[Theory]
	[InlineData("cisco_xr", "configure terminal")]
	[InlineData("juniper_junos", "configure")]
	[InlineData("paloalto_panos", "configure")]
	[InlineData("vyos", "configure")]
	[InlineData("huawei_vrpv8", "system-view")]
	[InlineData("nokia_srl", "enter candidate private")]
	public async Task CommitAsync_WhenEnteringConfigurationModeTimesOut_IsAPlainReadTimeout(string deviceType, string entryCommand)
	{
		// Arrange
		(ScriptedDeviceTransport transport, Func<IReadOnlyList<string>> commits) = AttachDevice(deviceType);
		// SR Linux names its candidate after the command, so the rule matches what the command starts with.
		transport.OnRegex("^" + Regex.Escape(entryCommand) + "[^\n]*", static match => [new ScriptChunk(match.Value + "\r\n")]);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<DeviceReadTimeoutException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.IsType<DeviceReadTimeoutException>(failure);
		Assert.DoesNotContain(transport.Writes, write => write.StartsWith("commit", StringComparison.Ordinal));
		Assert.Empty(commits());
	}

	#endregion

	#region The exception and custom drivers

	/// <summary>
	/// Verifies the shape of the exception: a NetTiller exception that is deliberately not a read exception, so retry and rollback
	/// logic keyed on read failures never handles it, with the partial output and inner exception carried as data.
	/// </summary>
	[Fact]
	public void Exception_IsANetTillerExceptionAndNotAReadException()
	{
		// Arrange
		DeviceReadTimeoutException inner = new("timed out");

		// Act
		DeviceCommitOutcomeUnknownException empty = new();
		DeviceCommitOutcomeUnknownException withMessage = new("unknown");
		DeviceCommitOutcomeUnknownException withInner = new("unknown", inner) { PartialOutput = "tail" };

		// Assert
		Assert.IsAssignableFrom<NetTillerException>(empty);
		Assert.False(typeof(DeviceReadException).IsAssignableFrom(typeof(DeviceCommitOutcomeUnknownException)));
		Assert.Null(empty.PartialOutput);
		Assert.Equal("unknown", withMessage.Message);
		Assert.Same(inner, withInner.InnerException);
		Assert.Equal("tail", withInner.PartialOutput);
	}

	/// <summary>
	/// Verifies that a driver that overrides only the commit hook keeps working when the session commits with a commit timeout: the hook is handed the request and the
	/// send reports the commit (the timeout, which such a driver does not honor, is ignored). The driver here is the Cisco IOS description with a commit hook of its own.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACustomDriverThatOverridesOnlyTheOldCommit_StillCommits()
	{
		// Arrange
		LegacyCommitDriver driver = new();
		DeviceDriverRegistry registry = AllDrivers.Registry.ToBuilder().Add("legacy_commit", () => driver).Build();
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("legacy_commit", _time, driverRegistry: registry));

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface Gi0/1"], new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(10) }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["legacy commit"], driver.Comments);
	}

	private sealed class LegacyCommitDriver() : DeviceDriver(CiscoDescriptors.Ios with { Name = "legacy_commit", Aliases = [] })
	{
		public List<string> Comments { get; } = [];

		public override bool SupportsCommit => true;

		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
		{
			Comments.Add("legacy commit");
			return ValueTask.FromResult(string.Empty);
		}
	}

	#endregion

	#region Options and the non-timeout path

	/// <summary>
	/// Verifies that a negative commit timeout is rejected by the session call before anything is written, and that zero is accepted.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithANegativeCommitTimeout_ThrowsBeforeWriting()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Assert.Throws<ArgumentOutOfRangeException>(() => { _ = session.CommitAsync(null, TimeSpan.FromSeconds(-1), Ct); });
		int writesAfterRejection = transport.Writes.Count;
		string zero = await session.CommitAsync(null, TimeSpan.Zero, Ct);

		// Assert
		Assert.Equal(writesAfterOpen, writesAfterRejection);
		Assert.Contains("commit complete", zero, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that a commit that completes is unchanged: the same output and the device's commit record, with and without a commit timeout.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task CommitAsync_WhenTheCommitCompletes_IsUnchangedWithOrWithoutACommitTimeout(string deviceType)
	{
		// Arrange
		(ScriptedDeviceTransport first, Func<IReadOnlyList<string>> firstCommits) = AttachDevice(deviceType);
		(ScriptedDeviceTransport second, Func<IReadOnlyList<string>> secondCommits) = AttachDevice(deviceType);
		await using DeviceSession plain = await TestSessions.OpenAsync(deviceType, first, _time);
		await using DeviceSession timed = await TestSessions.OpenAsync(deviceType, second, _time);

		// Act
		string plainOutput = await plain.CommitAsync(null, Ct);
		string timedOutput = await timed.CommitAsync(null, TimeSpan.FromSeconds(90), Ct);

		// Assert
		// Two sessions of SR Linux name their candidates differently.
		Assert.Equal(Regex.Replace(plainOutput, "nettiller-[0-9a-f]+", "nettiller"), Regex.Replace(timedOutput, "nettiller-[0-9a-f]+", "nettiller"));
		Assert.Single(firstCommits());
		Assert.Single(secondCommits());
	}

	#endregion

	// The comment of the tests that pass one: SR Linux refuses every commit comment, so its rows commit without.
	private static string? CommentFor(string deviceType) => deviceType == "nokia_srl" ? null : COMMENT;

	// A commit that hangs: the device echoes the line and then says nothing more.
	private static void HangCommit(ScriptedDeviceTransport transport) =>
		transport.OnRegex("^commit.*", static match => [new ScriptChunk(match.Value + "\r\n")]);

	private (ScriptedDeviceTransport Transport, Func<IReadOnlyList<string>> Commits) AttachDevice(string deviceType)
	{
		switch (deviceType)
		{
			case "cisco_xr":
				XrScript xr = new();
				return (xr.Attach(_time), () => xr.Commits);
			case "juniper_junos":
				JunosScript junos = new();
				return (junos.Attach(_time), () => junos.Commits);
			case "paloalto_panos":
				PanosScript panos = new();
				return (panos.Attach(_time), () => panos.Commits);
			case "vyos":
				VyosScript vyos = new();
				return (vyos.Attach(_time), () => vyos.Commits);
			case "huawei_vrpv8":
				HuaweiScript huawei = new(vrpv8: true);
				return (huawei.Attach(_time), () => huawei.Commits);
			case "nokia_srl":
				NokiaSrlScript srl = new();
				return (srl.Attach(_time), () => srl.Commits);
			default:
				throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "Not a commit-capable device type.");
		}
	}
}
