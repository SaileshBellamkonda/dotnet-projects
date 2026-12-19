// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the pre-flight check of the options of a configuration request: a commit comment the platform would refuse only after every configuration line is on
/// the device is refused before anything is sent, by the check itself, by <see cref="DeviceSession.SendConfigAsync"/>, and (through
/// <see cref="DeviceDriver.ThrowIfConfigWouldNotPersist"/>) before a client connects.
/// </summary>
/// <remarks>
/// The comment in these tests carries a marker word; no message may contain it, because a comment can hold a ticket text or worse.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigOptionsPreflightTests
{
	private const string MARKER = "TICKET-MARKER";

	private static readonly string[] _lines = ["set something"];

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets one row per commit platform and a comment it refuses.</summary>
	/// <returns>The rows: device type, comment.</returns>
	public static TheoryData<string, string> UnusableComments() => new()
	{
		{ "juniper_junos", $"{MARKER} \"quoted\"" },
		{ "juniper_junos", $"{MARKER} back\\slash" },
		{ "juniper_junos", $"{MARKER}\nsecond line" },
		{ "paloalto_panos", $"{MARKER} \"quoted\"" },
		{ "paloalto_panos", $"{MARKER}\rsecond line" },
		{ "vyos", $"{MARKER} \"quoted\"" },
		{ "vyos", $"{MARKER} $HOME" },
		{ "vyos", $"{MARKER} `id`" },
		{ "vyos", $"{MARKER}!" },
		{ "huawei_vrpv8", $"{MARKER} \"quoted\"" },
		{ "huawei_vrpv8", $"{MARKER} back\\slash" },
		{ "cisco_xr", $"{MARKER}\nsecond line" },
		{ "cisco_xr", $"{MARKER}\tTab" },

		// Any comment: the comment syntax of the SR Linux commit is not verified against a device, so the driver refuses every one.
		{ "nokia_srl", MARKER },
		{ "nokia_srl", $"{MARKER} \"quoted\"" },
	};

	#region The driver hook

	/// <summary>
	/// Verifies that a comment the platform refuses is an unsupported option with a message that names the device type and the rule but never quotes the comment.
	/// </summary>
	/// <param name="deviceType">The commit platform.</param>
	/// <param name="comment">The comment it refuses.</param>
	[Theory]
	[MemberData(nameof(UnusableComments))]
	public void ThrowIfConfigOptionsInvalid_WithAnUnusableCommentAndCommitAfter_ThrowsUnsupportedWithoutQuotingIt(string deviceType, string comment)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		ConfigOptions options = new() { CommitAfter = true, CommitComment = comment };

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, options));

		// Assert
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
		Assert.Contains("commit comment", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("(Parameter", failure.Message, StringComparison.Ordinal);
		Assert.IsAssignableFrom<ArgumentException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the comment is not looked at when nothing commits: staging on a shared candidate and every platform without a commit ignore it.
	/// </summary>
	/// <param name="deviceType">A device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_ios")]
	[InlineData("frr")]
	[InlineData("linux")]
	[InlineData("generic")]
	public void ThrowIfConfigOptionsInvalid_WithoutCommitAfter_AcceptsAnyComment(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		ConfigOptions options = new() { CommitAfter = false, CommitComment = $"{MARKER} \"x\"\n$`!", ErrorPattern = string.Empty };

		// Act
		Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, options));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that ordinary comments (a ticket number, a sentence, a hash sign, a percent sign, a bracket) and no comment at all pass on every commit platform.
	/// </summary>
	/// <param name="deviceType">The commit platform.</param>
	/// <param name="comment">A usable comment, or <see langword="null"/>.</param>
	[Theory]
	[InlineData("juniper_junos", null)]
	[InlineData("juniper_junos", "CHG #123 [JIRA-1] 100% done")]
	[InlineData("paloalto_panos", "Nightly change")]
	[InlineData("vyos", "Nightly change (v2)")]
	[InlineData("huawei_vrpv8", "CHG #123")]
	[InlineData("cisco_xr", "CHG \"quoted\" back\\slash")]
	[InlineData("cisco_xr", null)]
	[InlineData("nokia_srl", null)]
	public void ThrowIfConfigOptionsInvalid_WithAUsableComment_Passes(string deviceType, string? comment)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		ConfigOptions options = new() { CommitAfter = true, CommitComment = comment };

		// Act
		Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, options));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies the argument guards.
	/// </summary>
	[Fact]
	public void ThrowIfConfigOptionsInvalid_WithInvalidArguments_Throws()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("juniper_junos");

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, null!, _lines, new ConfigOptions()));
		Assert.Throws<ArgumentException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, " ", _lines, new ConfigOptions()));
		Assert.Throws<ArgumentNullException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, "juniper_junos", _lines, null!));
	}

	/// <summary>
	/// Verifies that the guard the one-shot client applies before it connects includes the option check, so an unusable comment is refused with the persistence rule.
	/// </summary>
	/// <param name="deviceType">The commit platform.</param>
	/// <param name="comment">The comment it refuses.</param>
	[Theory]
	[MemberData(nameof(UnusableComments))]
	public void ThrowIfConfigWouldNotPersist_WithCommitAndAnUnusableComment_ThrowsUnsupported(string deviceType, string comment)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		ConfigOptions options = new() { CommitAfter = true, CommitComment = comment };

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, _lines, options));

		// Assert
		Assert.DoesNotContain(MARKER, failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region The session

	/// <summary>
	/// Verifies that <see cref="DeviceSession.SendConfigAsync"/> refuses the comment before it writes anything: no configuration mode, no line, no
	/// staged candidate. Without the hook the lines were sent first and the commit failed afterwards with an <see cref="ArgumentException"/>.
	/// </summary>
	/// <param name="deviceType">The commit platform.</param>
	/// <param name="comment">The comment it refuses.</param>
	[Theory]
	[MemberData(nameof(UnusableComments))]
	public async Task SendConfigAsync_WithAnUnusableCommitComment_ThrowsBeforeWritingAnything(string deviceType, string comment)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);
		await session.SendConfigAsync(device.Lines, new ConfigOptions { CommitAfter = true }, Ct);
		int writesAfterFirstSend = device.Transport.Writes.Count;
		int commitsAfterFirstSend = device.Commits().Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(device.Lines, new ConfigOptions { CommitAfter = true, CommitComment = comment }, Ct));

		// Assert
		Assert.Equal(writesAfterFirstSend, device.Transport.Writes.Count);
		Assert.Equal(commitsAfterFirstSend, device.Commits().Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain(MARKER, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(device.Transport.Writes, write => write.Contains(MARKER, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the refusal leaves the shell known to be at a prompt (nothing was sent), so disposing the session still logs out gracefully, and that the
	/// session is usable afterwards.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterTheRefusal_TheSessionStaysUsable()
	{
		// Arrange
		Device device = NewDevice("juniper_junos");
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", device.Transport, _time);
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(device.Lines, new ConfigOptions { CommitAfter = true, CommitComment = "bad \"comment\"" }, Ct));

		// Act
		session.NoteOperationFailure(failure);
		ConfigResult result = await session.SendConfigAsync(device.Lines, new ConfigOptions { CommitAfter = true, CommitComment = "good comment" }, Ct);

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.True(result.Committed);
		Assert.Equal(["commit comment \"good comment\""], device.Commits());
	}

	/// <summary>
	/// Verifies that a commit comment that a platform refuses is ignored when the send does not commit (deliberate staging on a shared candidate).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutCommitAfter_IgnoresTheComment()
	{
		// Arrange
		Device device = NewDevice("juniper_junos");
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", device.Transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(device.Lines, new ConfigOptions { ExitConfigMode = false, CommitComment = "bad \"comment\"" }, Ct);

		// Assert
		Assert.False(result.Committed);
		Assert.Equal(device.Lines.Count, session.ConfigLinesSent);
	}

	#endregion

	private sealed record Device(ScriptedDeviceTransport Transport, Func<IReadOnlyList<string>> Commits, IReadOnlyList<string> Lines);

	private Device NewDevice(string deviceType)
	{
		switch (deviceType)
		{
			case "cisco_xr":
				XrScript xr = new();
				return new Device(xr.Attach(_time), () => xr.Commits, ["description uplink"]);
			case "juniper_junos":
				JunosScript junos = new();
				return new Device(junos.Attach(_time), () => junos.Commits, ["set system ntp server 10.0.0.1"]);
			case "paloalto_panos":
				PanosScript panos = new();
				return new Device(panos.Attach(_time), () => panos.Commits, ["set deviceconfig system hostname fw1"]);
			case "vyos":
				VyosScript vyos = new();
				return new Device(vyos.Attach(_time), () => vyos.Commits, ["set system time-zone UTC"]);
			case "huawei_vrpv8":
				HuaweiScript huawei = new(vrpv8: true);
				return new Device(huawei.Attach(_time), () => huawei.Commits, ["description uplink"]);
			case "nokia_srl":
				NokiaSrlScript srl = new();
				return new Device(srl.Attach(_time), () => srl.Commits, ["set / system information location \"nt-it\""]);
			default:
				throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "Not a commit-capable device type.");
		}
	}
}
