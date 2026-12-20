// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the checks made before anything is sent to a device: they read only the request and the capabilities of the platform, and they report every problem at once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PreflightTests
{
	private static readonly string[] _oneLine = ["hostname lab"];

	private static DescriptorDriver Immediate() => new DescriptorDriver(VendorDescriptors.CiscoIos());

	private static DescriptorDriver WithoutSave() => new DescriptorDriver(VendorDescriptors.Linux());

	private static DescriptorDriver SessionCandidate() => new DescriptorDriver(VendorDescriptors.Vyos());

	private static DescriptorDriver SessionCandidateWithoutSave() => new DescriptorDriver(VendorDescriptors.Vyos() with { Save = null });

	private static DescriptorDriver SharedCandidate() => new DescriptorDriver(VendorDescriptors.Vyos() with
	{
		Commit = VendorDescriptors.Vyos().Commit with { Lifetime = CandidateLifetime.Shared, DiscardOnExit = false, Reject = RejectModel.KeepsAccepted },
	});

	private static DescriptorDriver DiscardingCandidate() => new DescriptorDriver(VendorDescriptors.Vyos() with
	{
		Commit = VendorDescriptors.Vyos().Commit with
		{
			Lifetime = CandidateLifetime.Shared,
			DiscardOnExit = false,
			Reject = RejectModel.KeepsAccepted,
			DiscardCommand = "rollback 0",
			CandidateDiffCommand = "show | compare",
		},
	});

	private static IReadOnlyList<Exception> Check(DeviceDriver driver, IReadOnlyList<string> lines, ConfigOptions options) =>
		Preflight.CheckConfig(driver, "test_device", lines, options);

	/// <summary>
	/// Verifies that a plain request on a platform that applies lines at once has no problem.
	/// </summary>
	[Fact]
	public void CheckConfig_WithAPlainRequest_FindsNoProblem()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(Immediate(), _oneLine, new ConfigOptions());

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that a line with a line break or a control character is refused and that the message does not quote the line.
	/// </summary>
	[Theory]
	[InlineData("hostname lab\nreload")]
	[InlineData("hostname lab\r\nreload")]
	[InlineData("hostname\u001b[2J")]
	public void CheckConfig_WithAnUnsafeLine_ReturnsAnArgumentExceptionWithoutQuotingIt(string line)
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(Immediate(), [line], new ConfigOptions());

		// Assert
		ArgumentException problem = Assert.IsAssignableFrom<ArgumentException>(Assert.Single(problems));
		Assert.DoesNotContain("reload", problem.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hostname", problem.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that asking for a save on a platform without a save command is refused and that the message says what to remove.
	/// </summary>
	[Fact]
	public void CheckConfig_SaveAfterWithoutASaveCommand_IsUnsupported()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(WithoutSave(), _oneLine, new ConfigOptions { SaveAfter = true, ErrorPattern = string.Empty });

		// Assert
		DeviceUnsupportedException problem = Assert.IsType<DeviceUnsupportedException>(Assert.Single(problems));
		Assert.Contains("test_device", problem.Message, StringComparison.Ordinal);
		Assert.Contains("Remove SaveAfter", problem.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that on a platform that persists only by commit, a save request points to the commit, and that a commit-only request says there is nothing to save.
	/// </summary>
	[Fact]
	public void CheckConfig_SaveAfterOnACommitPlatformWithoutASaveCommand_PointsToTheCommit()
	{
		// Arrange
		DeviceDriver driver = SessionCandidateWithoutSave();

		// Act
		IReadOnlyList<Exception> withLines = Check(driver, _oneLine, new ConfigOptions { SaveAfter = true, CommitAfter = true });
		IReadOnlyList<Exception> withoutLines = Check(driver, [], new ConfigOptions { SaveAfter = true, CommitAfter = true });

		// Assert
		Assert.Contains("Remove SaveAfter and commit the change", Assert.IsType<DeviceUnsupportedException>(Assert.Single(withLines)).Message, StringComparison.Ordinal);
		Assert.Contains("nothing to save", Assert.IsType<DeviceUnsupportedException>(Assert.Single(withoutLines)).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, for every device type of the built-in drivers, what a session checks before it writes a send of lines that asks to save and does not commit: it is refused on each device type without a save command, so none of them can write
	/// the lines and fail only at the save, and on each that applies lines only at a commit, so none of them saves a configuration without the lines and reports them saved. It is accepted on every other.
	/// </summary>
	[Fact]
	public void ThrowIfConfigRequestInvalid_ForEveryBuiltInDeviceType_RefusesASaveWithoutACommitWhereItCannotHoldTheLines()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		ConfigOptions options = new() { SaveAfter = true };
		List<string> refused = [];

		// Act
		foreach (string deviceType in registry.DeviceTypes.Order(StringComparer.Ordinal))
		{
			DeviceDriver driver = registry.Resolve(deviceType);
			Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _oneLine, options));
			Assert.Equal(driver.Platform.Save is null || driver.RequiresCommitToPersist, failure is DeviceUnsupportedException);
			if (failure is not null)
			{
				refused.Add(deviceType);
			}
		}

		// Assert
		Assert.Equal(["brocade_vyos", "cisco_xr", "endpoint_only", "fortinet", "generic", "generic_termserver", "huawei_vrpv8", "juniper", "juniper_junos", "linux", "mikrotik_routeros", "nokia_srl", "paloalto_panos", "terminal_server", "vyatta_vyos", "vyos"], refused);
	}

	/// <summary>
	/// Verifies, for every device type of the built-in drivers, what a session checks before it writes a send that asks to commit and to save: it is refused on each device type that needs a commit and has no save command, so none of them
	/// commits and then fails on the save.
	/// </summary>
	[Fact]
	public void ThrowIfConfigRequestInvalid_ForEveryBuiltInDeviceType_RefusesASaveWithACommitWhereTheCommitIsWhatPersists()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		ConfigOptions options = new() { SaveAfter = true, CommitAfter = true };
		List<string> refused = [];

		// Act
		foreach (string deviceType in registry.DeviceTypes.Order(StringComparer.Ordinal))
		{
			DeviceDriver driver = registry.Resolve(deviceType);
			Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _oneLine, options));
			if (driver.RequiresCommitToPersist && failure is not null)
			{
				refused.Add(deviceType);
			}

			Assert.Equal(driver.Platform.Save is null || !driver.SupportsCommit, failure is DeviceUnsupportedException);
		}

		// Assert
		Assert.Equal(["cisco_xr", "juniper", "juniper_junos", "paloalto_panos"], refused);
	}

	/// <summary>
	/// Verifies that a commit on a platform without a commit model is refused.
	/// </summary>
	[Fact]
	public void CheckConfig_CommitAfterOnAPlatformWithoutCommit_IsUnsupported()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(Immediate(), _oneLine, new ConfigOptions { CommitAfter = true });

		// Assert
		Assert.Contains("does not support commit", Assert.IsType<DeviceUnsupportedException>(Assert.Single(problems)).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit alone is refused on a platform that drops its uncommitted lines when the session ends: a new session would commit nothing.
	/// </summary>
	[Fact]
	public void CheckConfig_CommitOnlyOnASessionCandidate_IsUnsupported()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(SessionCandidate(), [], new ConfigOptions { CommitAfter = true });

		// Assert
		Assert.Contains("commits nothing", Assert.IsType<DeviceUnsupportedException>(Assert.Single(problems)).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that lines without a commit on a platform that discards uncommitted changes when the session ends would be lost without an error, so they are refused.
	/// </summary>
	[Fact]
	public void CheckConfig_LinesWithoutACommitOnASessionCandidate_WouldBeLost()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(SessionCandidate(), _oneLine, new ConfigOptions());
		IReadOnlyList<Exception> committed = Check(SessionCandidate(), _oneLine, new ConfigOptions { CommitAfter = true });

		// Assert
		Assert.Contains("lost without an error", Assert.IsType<DeviceConfigException>(Assert.Single(problems)).Message, StringComparison.Ordinal);
		Assert.Empty(committed);
	}

	/// <summary>
	/// Verifies that the refusal of lines without a commit on a session candidate reports that the device was not touched: nothing was sent.
	/// </summary>
	[Fact]
	public void CheckConfig_LinesWithoutACommitOnASessionCandidate_ReportNoImpactOnTheDevice()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(SessionCandidate(), _oneLine, new ConfigOptions());

		// Assert
		Assert.Equal(DeviceStateImpact.None, Assert.IsType<DeviceConfigException>(Assert.Single(problems)).DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the refusal of lines without a commit on a shared candidate reports that the device was not touched: nothing was sent.
	/// </summary>
	[Fact]
	public void CheckConfig_LinesWithoutACommitOnASharedCandidate_ReportNoImpactOnTheDevice()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(SharedCandidate(), _oneLine, new ConfigOptions());

		// Assert
		Assert.Equal(DeviceStateImpact.None, Assert.IsType<DeviceConfigException>(Assert.Single(problems)).DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that on a shared candidate, lines left pending by leaving the mode or by saving are refused, and that staying in the mode to stage them is accepted.
	/// </summary>
	[Fact]
	public void CheckConfig_LinesWithoutACommitOnASharedCandidate_AreRefusedUnlessStaged()
	{
		// Arrange
		DeviceDriver driver = SharedCandidate();

		// Act
		IReadOnlyList<Exception> leaving = Check(driver, _oneLine, new ConfigOptions());
		IReadOnlyList<Exception> staging = Check(driver, _oneLine, new ConfigOptions { ExitConfigMode = false });

		// Assert
		Assert.Contains("stays pending", Assert.IsType<DeviceConfigException>(Assert.Single(leaving)).Message, StringComparison.Ordinal);
		Assert.Empty(staging);
	}

	/// <summary>
	/// Verifies that saving from the configuration prompt while staying in the mode is refused as a contradiction.
	/// </summary>
	[Fact]
	public void CheckConfig_SaveAfterWhileStayingInConfigurationMode_IsAContradiction()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(Immediate(), _oneLine, new ConfigOptions { SaveAfter = true, EnterConfigMode = true, ExitConfigMode = false });

		// Assert
		Assert.Contains("SaveAfter cannot be combined", Assert.IsType<DeviceUnsupportedException>(Assert.Single(problems)).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies each way a candidate discard can be misused, one request at a time.
	/// </summary>
	[Theory]
	[InlineData(false, true, true, "x", 1, "requires ConfigOptions.CommitAfter")]
	[InlineData(true, false, true, "x", 1, "ExitConfigMode = false")]
	[InlineData(true, true, true, null, 1, "ConfigOptions.ErrorPattern")]
	[InlineData(true, true, true, "", 1, "ConfigOptions.ErrorPattern")]
	[InlineData(true, true, true, "x", 0, "without configuration lines")]
	public void CheckConfig_DiscardMisuse_IsRefusedWithTheReason(bool commit, bool exit, bool discard, string? errorPattern, int lineCount, string expected)
	{
		// Arrange
		string[] lines = [.. Enumerable.Repeat("set x", lineCount)];
		ConfigOptions options = new() { CommitAfter = commit, ExitConfigMode = exit, DiscardCandidateOnError = discard, ErrorPattern = errorPattern };

		// Act
		IReadOnlyList<Exception> problems = Check(DiscardingCandidate(), lines, options);

		// Assert
		Assert.Contains(problems, problem => problem is DeviceUnsupportedException && problem.Message.Contains(expected, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a discard on a platform that cannot discard is refused.
	/// </summary>
	[Fact]
	public void CheckConfig_DiscardOnAPlatformThatCannotDiscard_IsUnsupported()
	{
		// Arrange
		// Act
		IReadOnlyList<Exception> problems = Check(Immediate(), _oneLine, new ConfigOptions { DiscardCandidateOnError = true });

		// Assert
		Assert.Contains("cannot discard a candidate", Assert.IsType<DeviceUnsupportedException>(Assert.Single(problems)).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit line among the lines of a discarding request is refused with its line number and without quoting it.
	/// </summary>
	[Fact]
	public void CheckConfig_DiscardWithACommitLineAmongTheLines_NamesTheLineNumberOnly()
	{
		// Arrange
		ConfigOptions options = new() { DiscardCandidateOnError = true, CommitAfter = true, ErrorPattern = "x" };

		// Act
		IReadOnlyList<Exception> problems = Check(DiscardingCandidate(), ["set a", "commit comment hunter2"], options);

		// Assert
		DeviceUnsupportedException problem = Assert.IsType<DeviceUnsupportedException>(Assert.Single(problems));
		Assert.Contains("line number 2", problem.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", problem.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a correct discarding request has no problem.
	/// </summary>
	[Fact]
	public void CheckConfig_ACorrectDiscardRequest_FindsNoProblem()
	{
		// Arrange
		ConfigOptions options = new() { DiscardCandidateOnError = true, CommitAfter = true, ErrorPattern = "Error" };

		// Act
		IReadOnlyList<Exception> problems = Check(DiscardingCandidate(), ["set a", "set b"], options);

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that a request with several faults reports all of them, in the order of the checks, so a caller fixes it in one round.
	/// </summary>
	[Fact]
	public void CheckConfig_WithSeveralFaults_ReportsEveryOneInOrder()
	{
		// Arrange
		ConfigOptions options = new() { SaveAfter = true, EnterConfigMode = true, ExitConfigMode = false, DiscardCandidateOnError = true, CommitAfter = true };

		// Act
		IReadOnlyList<Exception> problems = Check(Immediate(), ["bad\nline"], options);

		// Assert
		Assert.True(problems.Count >= 4, $"Only {problems.Count} problems were reported.");
		Assert.IsAssignableFrom<ArgumentException>(problems[0]);
		Assert.All(problems.Skip(1), static problem => Assert.IsType<DeviceUnsupportedException>(problem));
	}

	/// <summary>
	/// Verifies that the throwing form throws the first problem, of the same type as the first of the list.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_ThrowsTheFirstProblem()
	{
		// Arrange
		DeviceDriver driver = SessionCandidateWithoutSave();
		ConfigOptions options = new() { SaveAfter = true, CommitAfter = true, EnterConfigMode = true, ExitConfigMode = false };
		IReadOnlyList<Exception> all = Check(driver, _oneLine, options);

		// Act
		Exception thrown = Assert.ThrowsAny<Exception>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "test_device", _oneLine, options));

		// Assert
		Assert.True(all.Count >= 2, "The request has two faults.");
		Assert.IsType(all[0].GetType(), thrown);
		Assert.Equal(all[0].Message, thrown.Message);
	}

	/// <summary>
	/// Verifies that the driver method on the public driver class runs the same checks.
	/// </summary>
	[Fact]
	public void DriverMethod_RunsTheSameChecks()
	{
		// Arrange
		DeviceDriver driver = SessionCandidate();

		// Act
		DeviceConfigException error = Assert.Throws<DeviceConfigException>(() => driver.ThrowIfConfigWouldNotPersist("vyos", _oneLine, new ConfigOptions()));

		// Assert
		Assert.Contains("vyos", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a capability that a subclass overrides is honoured by the checks, because the engine reads the capabilities only through the virtual members.
	/// </summary>
	[Fact]
	public void CheckConfig_HonoursAnOverriddenCapability()
	{
		// Arrange
		DeviceDriver plain = WithoutSave();
		DeviceDriver overridden = new CommitCapableDriver();
		ConfigOptions options = new() { CommitAfter = true, ErrorPattern = string.Empty };

		// Act
		IReadOnlyList<Exception> refused = Check(plain, _oneLine, options);
		IReadOnlyList<Exception> accepted = Check(overridden, _oneLine, options);

		// Assert
		Assert.Single(refused);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that a read that was cut off at the output limit can never confirm a change, whatever text it holds.
	/// </summary>
	[Theory]
	[InlineData(true, true, VerifyOutcome.Unverifiable)]
	[InlineData(true, false, VerifyOutcome.Unverifiable)]
	[InlineData(false, true, VerifyOutcome.Verified)]
	[InlineData(false, false, VerifyOutcome.Mismatch)]
	public void Judge_TreatsATruncatedReadAsUnverifiable(bool truncated, bool confirmed, VerifyOutcome expected)
	{
		// Arrange
		// Act
		VerifyOutcome outcome = Preflight.Judge(truncated, confirmed);

		// Assert
		Assert.Equal(expected, outcome);
	}

	/// <summary>
	/// Verifies that the checks refuse missing arguments.
	/// </summary>
	[Fact]
	public void CheckConfig_WithMissingArguments_Throws()
	{
		// Arrange
		DeviceDriver driver = Immediate();

		// Act
		// Assert
		_ = Assert.Throws<ArgumentNullException>(() => Preflight.CheckConfig(null!, "x", _oneLine, new ConfigOptions()));
		_ = Assert.Throws<ArgumentException>(() => Preflight.CheckConfig(driver, " ", _oneLine, new ConfigOptions()));
		_ = Assert.Throws<ArgumentNullException>(() => Preflight.CheckConfig(driver, "x", null!, new ConfigOptions()));
		_ = Assert.Throws<ArgumentNullException>(() => Preflight.CheckConfig(driver, "x", _oneLine, null!));
	}

	#region A rejection that could not be detected

	/// <summary>
	/// Verifies that a send with lines, no error pattern of its own and a platform that has no default one is refused: a rejected line would read as accepted. The message is fixed text that names
	/// the device type and the option, states both ways out (a pattern, or an empty string), and never quotes a line.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("generic_termserver")]
	[InlineData("terminal_server")]
	public void CheckConfig_WithLinesAndNoPatternOnAPlatformWithoutADefault_IsRefusedWithBothWaysOut(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		IReadOnlyList<Exception> problems = Preflight.CheckConfig(driver, deviceType, ["secret-looking line"], new ConfigOptions());

		// Assert
		DeviceUnsupportedException problem = Assert.IsType<DeviceUnsupportedException>(Assert.Single(problems));
		Assert.Contains(deviceType, problem.Message, StringComparison.Ordinal);
		Assert.Contains("ConfigOptions.ErrorPattern", problem.Message, StringComparison.Ordinal);
		Assert.Contains("pass a pattern that matches what this platform prints for a rejected line", problem.Message, StringComparison.Ordinal);
		Assert.Contains("pass an empty string to accept that a rejected line is reported as accepted", problem.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-looking", problem.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, problem.DeviceStateImpact);
		_ = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, ["secret-looking line"], new ConfigOptions()));
		_ = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, ["secret-looking line"], new ConfigOptions()));
	}

	/// <summary>
	/// Verifies that the two ways out work on the same platforms: an explicit empty string (detection off, on purpose) and a pattern of the caller's own.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	/// <param name="pattern">The pattern of the request.</param>
	[Theory]
	[InlineData("linux", "")]
	[InlineData("generic", "")]
	[InlineData("generic_termserver", "")]
	[InlineData("terminal_server", "")]
	[InlineData("linux", "command not found")]
	[InlineData("generic", "% Invalid")]
	[InlineData("generic_termserver", "% Invalid")]
	[InlineData("terminal_server", "% Invalid")]
	public void CheckConfig_WithAPatternOrAnExplicitEmptyOne_FindsNoProblem(string deviceType, string pattern)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		IReadOnlyList<Exception> problems = Preflight.CheckConfig(driver, deviceType, _oneLine, new ConfigOptions { ErrorPattern = pattern });

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that a platform that has a default pattern of its own is not refused when the request names none.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has a default error pattern.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("mikrotik_routeros")]
	[InlineData("fortinet")]
	public void CheckConfig_WithNoPatternOnAPlatformWithADefault_FindsNoProblem(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		IReadOnlyList<Exception> problems = Preflight.CheckConfig(driver, deviceType, _oneLine, new ConfigOptions());

		// Assert
		Assert.NotEmpty(driver.DefaultErrorPattern);
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that the rule reads the driver and not a list of platform names: a custom driver whose default pattern is empty is refused too, and one that has a default is not.
	/// </summary>
	[Fact]
	public void CheckConfig_WithACustomDriverWithoutADefaultPattern_IsRefused()
	{
		// Arrange
		DescriptorDriver withoutDefault = new(VendorDescriptors.Linux());
		DescriptorDriver withDefault = Immediate();

		// Act
		IReadOnlyList<Exception> refused = Preflight.CheckConfig(withoutDefault, "custom_device", _oneLine, new ConfigOptions());
		IReadOnlyList<Exception> accepted = Preflight.CheckConfig(withDefault, "custom_device", _oneLine, new ConfigOptions());

		// Assert
		Assert.Empty(withoutDefault.DefaultErrorPattern);
		_ = Assert.IsType<DeviceUnsupportedException>(Assert.Single(refused));
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that a send with no lines (a commit only, a save only) is not refused: there is no line to reject.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("terminal_server")]
	public void CheckConfig_WithNoLinesOnAPlatformWithoutADefault_FindsNoProblem(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		IReadOnlyList<Exception> problems = Preflight.CheckConfig(driver, deviceType, [], new ConfigOptions());

		// Assert
		Assert.Empty(problems);
	}

	#endregion

	/// <summary>A driver for a platform without a commit model that nevertheless says it can commit.</summary>
	private sealed class CommitCapableDriver() : DeviceDriver(VendorDescriptors.Linux())
	{
		public override bool SupportsCommit => true;
	}
}
