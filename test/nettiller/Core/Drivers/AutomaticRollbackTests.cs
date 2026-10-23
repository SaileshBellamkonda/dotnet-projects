// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the automatic rollback of the platforms with a shared candidate configuration (Junos, PAN-OS): a committing send that fails discards what it staged, without the caller asking for it, and only a candidate that
/// read as clean before the first line is ever discarded.
/// </summary>
/// <remarks>The commands that read and discard the candidate are unverified against real devices; these are transcripts of the scripted simulators.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AutomaticRollbackTests
{
	private const string JUNOS = "juniper_junos";

	private const string PANOS = "paloalto_panos";

	private const string FIRST_LINE = "set system ntp server 10.0.0.1";

	private const string BOGUS_LINE = "set bogus statement";

	private const string OTHER_ADMIN_LINE = "set system ntp server 9.9.9.9";

	private static readonly string[] _lines = [FIRST_LINE, BOGUS_LINE, "set never sent"];

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ConfigOptions Commit => new() { CommitAfter = true };

	/// <summary>
	/// Verifies that a rejected line, detected through the pattern of the driver, discards the candidate that was read as clean before the first line.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData(PANOS)]
	public async Task SendConfigAsync_WhenALineIsRejected_DiscardsTheLinesOfTheSend(string deviceType)
	{
		// Arrange
		Device device = new(deviceType, _time);
		device.Rejected.Add(BOGUS_LINE);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(_lines, Commit, Ct));

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.Empty(device.Pending);
		Assert.Single(device.Discards);
		Assert.False(device.InConfig);
		string[] writes = [.. device.Transport.Writes];
		Assert.InRange(Array.IndexOf(writes, device.DiffCommand), 0, Array.IndexOf(writes, FIRST_LINE + "\n") - 1);
		Assert.DoesNotContain("commit\n", writes);
	}

	/// <summary>
	/// Verifies that a refused commit discards the lines that are still pending.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData(PANOS)]
	public async Task SendConfigAsync_WhenTheCommitIsRefused_DiscardsTheLinesOfTheSend(string deviceType)
	{
		// Arrange
		Device device = new(deviceType, _time);
		device.FailCommits();
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([FIRST_LINE], Commit, Ct));

		// Assert
		Assert.Null(exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Empty(device.Pending);
		Assert.Single(device.Discards);
		Assert.False(device.InConfig);
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a refused commit that left nothing pending is not reported as discarded: a reply without the marker of success does not prove that nothing was applied.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheRefusedCommitLeftNothingPending_LeavesTheCountUnknown()
	{
		// Arrange
		Device device = new(JUNOS, _time);
		device.FailCommits();
		await using DeviceSession session = await TestSessions.OpenAsync(JUNOS, device.Transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["edit interfaces"], Commit, Ct));

		// Assert
		Assert.Null(exception.RetainedLineCount);
		Assert.Empty(device.Discards);
	}

	/// <summary>
	/// Verifies that a candidate that already holds lines is never discarded and never refuses the send: the failed send leaves its lines pending beside them.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData(PANOS)]
	public async Task SendConfigAsync_WhenTheCandidateIsDirty_SendsAndDiscardsNothing(string deviceType)
	{
		// Arrange
		Device device = new(deviceType, _time);
		device.Seed(OTHER_ADMIN_LINE);
		device.Rejected.Add(BOGUS_LINE);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, device.Transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(_lines, Commit, Ct));

		// Assert
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Equal([OTHER_ADMIN_LINE, FIRST_LINE], device.Pending);
		Assert.Empty(device.Discards);
		Assert.DoesNotContain("9.9.9.9", exception.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a candidate that cannot be read is treated as one that holds lines.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheCandidateCannotBeRead_SendsAndDiscardsNothing()
	{
		// Arrange
		JunosScript device = new() { RejectCompare = true };
		device.RejectedConfig.Add(BOGUS_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(JUNOS, transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(_lines, Commit, Ct));

		// Assert
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Empty(device.Rollbacks);
		Assert.Equal([FIRST_LINE], device.Pending);
	}

	/// <summary>
	/// Verifies that a discard the device does not carry out is not reported as one.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheDiscardIsRejected_KeepsTheCountOfTheLines()
	{
		// Arrange
		JunosScript device = new() { RejectRollback = true };
		device.RejectedConfig.Add(BOGUS_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(JUNOS, transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(_lines, Commit, Ct));

		// Assert
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Equal([FIRST_LINE], device.Pending);
	}

	/// <summary>
	/// Verifies that a line without an answer discards nothing: what the device did is not known.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenALineGetsNoAnswer_DiscardsNothing()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(JUNOS, transport, _time);
		transport.On("set stuck\n", string.Empty);

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([FIRST_LINE, "set stuck"], Commit, Ct));

		// Assert
		Assert.Empty(device.Rollbacks);
		Assert.Equal([FIRST_LINE], device.Candidate);
	}

	/// <summary>
	/// Verifies which sends never read the candidate and so roll nothing back: the option off, a send that does not commit, one that stays in the configuration mode, one that leaves entering it to the caller, and one with a commit
	/// command among its lines. A rejected line then leaves the lines pending, as before.
	/// </summary>
	/// <param name="shape">Which send.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("off")]
	[InlineData("stage")]
	[InlineData("stay")]
	[InlineData("entered")]
	[InlineData("commit-line")]
	public async Task SendConfigAsync_OutsideTheConditions_NeverReadsOrDiscardsTheCandidate(string shape)
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add(BOGUS_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(JUNOS, transport, _time);
		ConfigOptions options = shape switch
		{
			"off" => Commit with { AutomaticRollback = false },
			"stage" => new ConfigOptions(),
			"stay" => Commit with { ExitConfigMode = false },
			"entered" => Commit with { EnterConfigMode = false },
			_ => Commit,
		};
		if (shape == "entered")
		{
			_ = await session.SendConfigAsync([], new ConfigOptions { ExitConfigMode = false }, Ct);
		}

		string[] lines = shape == "commit-line" ? [FIRST_LINE, "commit", BOGUS_LINE] : _lines;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(lines, options, Ct));

		// Assert
		Assert.Equal(0, device.CompareCount);
		Assert.Empty(device.Rollbacks);
	}

	/// <summary>
	/// Verifies that the update verb of a package turns the automatic rollback of its driver off, and that a second call with the default turns it on again.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="enabled">The setting of the last call.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(JUNOS, false)]
	[InlineData(JUNOS, true)]
	[InlineData(PANOS, false)]
	[InlineData(PANOS, true)]
	public async Task SendConfigAsync_OnADriverThatTheHostChanged_FollowsItsSetting(string deviceType, bool enabled)
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers
			.UpdateJuniperDriver(static options => options.AutomaticRollback = false)
			.UpdatePaloAltoDriver(static options => options.AutomaticRollback = false)
			.UpdateJuniperDriver(options => options.AutomaticRollback = enabled)
			.UpdatePaloAltoDriver(options => options.AutomaticRollback = enabled));
		Device device = new(deviceType, _time);
		device.Rejected.Add(BOGUS_LINE);
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options(deviceType, _time, driverRegistry: registry));

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(_lines, Commit, Ct));

		// Assert
		Assert.Equal(enabled ? 0 : 1, exception.RetainedLineCount);
		Assert.Equal(enabled, device.Transport.Writes.Contains(device.DiffCommand));
		Assert.Equal(enabled ? 1 : 0, device.Discards.Count);
	}

	/// <summary>
	/// Verifies that only Junos and PAN-OS roll back by themselves.
	/// </summary>
	/// <param name="deviceType">A device type.</param>
	/// <param name="expected">Whether the driver rolls back failed sends.</param>
	[Theory]
	[InlineData(JUNOS, true)]
	[InlineData(PANOS, true)]
	[InlineData("cisco_ios", false)]
	[InlineData("cisco_xr", false)]
	[InlineData("vyos", false)]
	[InlineData("huawei_vrpv8", false)]
	[InlineData("nokia_srl", false)]
	[InlineData("generic", false)]
	public void RollsBackFailedSends_ByDriver_IsTrueOnlyOnTheSharedCandidatePlatforms(string deviceType, bool expected) =>
		Assert.Equal(expected, AllDrivers.Registry.Resolve(deviceType).RollsBackFailedSends);

	/// <summary>
	/// Verifies that a description cannot ask for the automatic rollback where no shared candidate can be read and discarded.
	/// </summary>
	/// <param name="deviceType">A device type without a shared candidate.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("nokia_srl")]
	public void Validate_WithAutomaticRollbackWithoutASharedCandidate_ReportsIt(string deviceType)
	{
		// Arrange
		PlatformDescriptor descriptor = AllDrivers.Registry.Resolve(deviceType).Platform;

		// Act
		IReadOnlyList<PlatformViolation> violations = (descriptor with { Commit = descriptor.Commit with { AutomaticRollback = true } }).Validate();

		// Assert
		Assert.Contains(violations, static violation => violation.Path.Contains("Commit", StringComparison.Ordinal));
	}

	// One of the two simulators behind the members the tests share.
	private sealed class Device
	{
		private readonly JunosScript? _junos;

		private readonly PanosScript? _panos;

		internal Device(string deviceType, ManualTimeProvider time)
		{
			if (deviceType == JUNOS)
			{
				_junos = new JunosScript();
				Transport = _junos.Attach(time);
			}
			else
			{
				_panos = new PanosScript();
				Transport = _panos.Attach(time);
			}
		}

		internal ScriptedDeviceTransport Transport { get; }

		internal HashSet<string> Rejected => _junos?.RejectedConfig ?? _panos!.RejectedConfig;

		internal bool InConfig => _junos?.InConfig ?? _panos!.InConfig;

		// Junos keeps what a session left behind apart from the candidate of the session that is in the mode.
		internal IReadOnlyList<string> Pending => _junos is null ? _panos!.Candidate : [.. _junos.Pending, .. _junos.Candidate];

		internal IReadOnlyList<string> Discards => _junos?.Rollbacks ?? _panos!.Reverts;

		internal string DiffCommand => _junos is null ? "run show config diff\n" : "show | compare\n";

		internal void Seed(string line)
		{
			_junos?.SeedPending(line);
			_panos?.SeedCandidate(line);
		}

		internal void FailCommits()
		{
			if (_junos is not null)
			{
				_junos.FailCommits = true;
			}
			else
			{
				_panos!.FailCommits = true;
			}
		}
	}
}
