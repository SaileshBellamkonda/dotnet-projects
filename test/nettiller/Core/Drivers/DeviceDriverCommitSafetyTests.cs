// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Table-driven tests of <see cref="DeviceDriver.ThrowIfConfigWouldNotPersist"/> over every registered device type: the guard must
/// fire exactly where a change would be lost or left pending, and nowhere else.
/// </summary>
/// <remarks>
/// The expected outcomes are written down per platform family here, independently of the driver flags, and the families are pinned
/// to the flags (<see cref="DeviceDriver.RequiresCommitToPersist"/>, <see cref="DeviceDriver.DiscardsUncommittedOnExit"/>), so a
/// new driver or a flipped flag fails a test instead of silently changing what is guarded.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverCommitSafetyTests
{
	private static readonly string[] _lines = ["set something"];

	/// <summary>How a platform family treats configuration that is not committed.</summary>
	private enum Family
	{
		/// <summary>No commit model and a save command: nothing is guarded.</summary>
		None,

		/// <summary>No commit model and no save command (<c>linux</c>, <c>endpoint_only</c>, <c>fortinet</c>, <c>generic</c>, <c>mikrotik_routeros</c>): only a save is refused, because it could only fail after the change is applied.</summary>
		NoCommitNoSave,

		/// <summary>IOS-XR: session-scoped candidate, no save command.</summary>
		CiscoXr,

		/// <summary>Junos: shared candidate, no save command.</summary>
		Junos,

		/// <summary>PAN-OS: shared candidate, no save command.</summary>
		PanOs,

		/// <summary>VyOS: session-scoped candidate, has a save command.</summary>
		Vyos,

		/// <summary>Huawei VRPv8: session-scoped candidate (conservative), has a save command.</summary>
		HuaweiVrpv8,

		/// <summary>Nokia SR Linux: a private candidate that the device keeps across sessions and the driver discards (so session-scoped for the guard), has a save command.</summary>
		NokiaSrl,
	}

	/// <summary>What the guard is expected to do.</summary>
	private enum Expected
	{
		/// <summary>Nothing is thrown.</summary>
		Allowed,

		/// <summary>A <see cref="DeviceConfigException"/> is thrown.</summary>
		ConfigRejected,

		/// <summary>A <see cref="DeviceUnsupportedException"/> is thrown.</summary>
		Unsupported,
	}

	/// <summary>Gets one row per registered device type and flag combination.</summary>
	/// <returns>The rows: device type, line count, exit, save, commit.</returns>
	public static TheoryData<string, int, bool, bool, bool> AllDeviceTypesAndFlags()
	{
		TheoryData<string, int, bool, bool, bool> rows = [];
		int[] lineCounts = [0, 1];
		bool[] flags = [false, true];
		foreach (string deviceType in AllDrivers.Registry.DeviceTypes)
		{
			foreach (int lines in lineCounts)
			{
				foreach (bool exit in flags)
				{
					foreach (bool save in flags)
					{
						foreach (bool commit in flags)
						{
							rows.Add(deviceType, lines, exit, save, commit);
						}
					}
				}
			}
		}

		return rows;
	}

	#region Classification

	/// <summary>
	/// Verifies that every registered driver is in exactly the family the tables below assume, and that its flags agree.
	/// </summary>
	[Fact]
	public void Registry_EveryDriver_MatchesItsFamilyFlags()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		foreach (string deviceType in registry.DeviceTypes)
		{
			// Act
			DeviceDriver driver = registry.Resolve(deviceType);
			Family family = FamilyOf(driver);

			// Assert
			bool commitModel = family is not (Family.None or Family.NoCommitNoSave);
			bool sessionScoped = family is Family.CiscoXr or Family.Vyos or Family.HuaweiVrpv8 or Family.NokiaSrl;
			bool hasSave = family is Family.None or Family.Vyos or Family.HuaweiVrpv8 or Family.NokiaSrl;
			Assert.True(commitModel == driver.RequiresCommitToPersist, $"{deviceType}: RequiresCommitToPersist.");
			Assert.True(!commitModel || driver.SupportsCommit, $"{deviceType}: a commit-model driver must support commit.");
			Assert.True(sessionScoped == driver.DiscardsUncommittedOnExit, $"{deviceType}: DiscardsUncommittedOnExit.");
			Assert.True(hasSave == (driver.Platform.Save is not null), $"{deviceType}: SaveConfigCommand.");
		}
	}

	/// <summary>
	/// Verifies that the registry contains every commit-model family the tables cover.
	/// </summary>
	[Fact]
	public void Registry_ContainsEveryCommitModelFamily()
	{
		// Act
		HashSet<Family> families = [.. AllDrivers.Registry.DeviceTypes.Select(deviceType => FamilyOf(AllDrivers.Registry.Resolve(deviceType)))];

		// Assert
		Assert.Contains(Family.None, families);
		Assert.Contains(Family.NoCommitNoSave, families);
		Assert.Contains(Family.CiscoXr, families);
		Assert.Contains(Family.Junos, families);
		Assert.Contains(Family.PanOs, families);
		Assert.Contains(Family.Vyos, families);
		Assert.Contains(Family.HuaweiVrpv8, families);
		Assert.Contains(Family.NokiaSrl, families);
	}

	#endregion

	#region ThrowIfConfigWouldNotPersist

	/// <summary>
	/// Verifies, for every registered device type and every flag combination, that the guard fires exactly where the platform family
	/// says it must, with the expected exception type.
	/// </summary>
	/// <param name="deviceType">The registered device type.</param>
	/// <param name="lineCount">The number of configuration lines (0 = a save-only or commit-only call).</param>
	/// <param name="exit">Whether configuration mode is left.</param>
	/// <param name="save">Whether the configuration is saved.</param>
	/// <param name="commit">Whether the change is committed.</param>
	[Theory]
	[MemberData(nameof(AllDeviceTypesAndFlags))]
	public void ThrowIfConfigWouldNotPersist_ForEveryDriverAndFlagCombination_GuardsExactlyPerTheRule(string deviceType, int lineCount, bool exit, bool save, bool commit)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		Family family = FamilyOf(driver);
		string[] commands = lineCount == 0 ? [] : _lines;

		// The guard under test is the persistence rule; the empty pattern is the explicit opt-out, so a platform without a default error pattern is not refused for that.
		ConfigOptions options = new() { ExitConfigMode = exit, SaveAfter = save, CommitAfter = commit, ErrorPattern = string.Empty };
		Expected expected = ExpectedFor(family, lineCount, exit, save, commit);

		// Act
		Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, commands, options));

		// Assert
		string context = $"{deviceType} lines={lineCount} exit={exit} save={save} commit={commit}";
		switch (expected)
		{
			case Expected.Allowed:
				Assert.True(failure is null, $"{context}: expected no guard but got {failure?.GetType().Name}.");
				break;
			case Expected.ConfigRejected:
				Assert.True(failure?.GetType() == typeof(DeviceConfigException), $"{context}: expected DeviceConfigException but got {failure?.GetType().Name ?? "nothing"}.");
				break;
			default:
				Assert.True(failure?.GetType() == typeof(DeviceUnsupportedException), $"{context}: expected DeviceUnsupportedException but got {failure?.GetType().Name ?? "nothing"}.");
				break;
		}
	}

	/// <summary>
	/// Verifies that a one-shot send of lines without a commit is rejected with discard wording on a session-scoped candidate and with
	/// pending wording on a shared candidate, and that the message names the way out and carries nothing from a device.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expectedFragment">A fragment that identifies the wording.</param>
	[Theory]
	[InlineData("cisco_xr", "discards uncommitted changes")]
	[InlineData("vyos", "discards uncommitted changes")]
	[InlineData("huawei_vrpv8", "discards uncommitted changes")]
	[InlineData("nokia_srl", "discards uncommitted changes")]
	[InlineData("juniper_junos", "stays pending in the shared candidate")]
	[InlineData("paloalto_panos", "stays pending in the shared candidate")]
	public void ThrowIfConfigWouldNotPersist_WithLinesAndNoCommit_ExplainsWhatWouldHappen(string deviceType, string expectedFragment)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		DeviceConfigException failure = Assert.Throws<DeviceConfigException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, _lines, new ConfigOptions()));

		// Assert
		Assert.Contains(expectedFragment, failure.Message, StringComparison.Ordinal);
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set something", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.Command);
		Assert.Null(failure.Output);
		Assert.Null(failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the deliberate staging mode stays allowed on a shared candidate and is rejected on a session-scoped one, where
	/// the one-shot call's session would drop the change.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_StayInCandidateMode_IsAllowedOnlyOnSharedCandidates()
	{
		// Arrange
		ConfigOptions staging = new() { ExitConfigMode = false };

		// Act
		Exception? junos = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("juniper_junos"), "juniper_junos", _lines, staging));
		Exception? panos = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("paloalto_panos"), "paloalto_panos", _lines, staging));
		Exception? xr = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("cisco_xr"), "cisco_xr", _lines, staging));

		// Assert
		Assert.Null(junos);
		Assert.Null(panos);
		Assert.IsType<DeviceConfigException>(xr);
	}

	/// <summary>
	/// Verifies that a save-only call is not guarded on a platform that can save, and that a commit-only call is refused only where a
	/// new session has nothing to commit.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithNoLines_SaveOnlyIsAllowedAndCommitOnlyDependsOnTheCandidateScope()
	{
		// Arrange
		ConfigOptions saveOnly = new() { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true };
		ConfigOptions commitOnly = new() { CommitAfter = true };

		// Act
		Exception? vyosSave = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("vyos"), "vyos", [], saveOnly));
		Exception? vrpv8Save = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("huawei_vrpv8"), "huawei_vrpv8", [], saveOnly));
		Exception? srlSave = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("nokia_srl"), "nokia_srl", [], saveOnly));
		Exception? junosCommit = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("juniper_junos"), "juniper_junos", [], commitOnly));
		Exception? panosCommit = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("paloalto_panos"), "paloalto_panos", [], commitOnly));
		DeviceUnsupportedException xrCommit = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("cisco_xr"), "cisco_xr", [], commitOnly));
		DeviceUnsupportedException srlCommit = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(AllDrivers.Registry.Resolve("nokia_srl"), "nokia_srl", [], commitOnly));

		// Assert
		Assert.Null(vyosSave);
		Assert.Null(vrpv8Save);
		Assert.Null(srlSave);
		Assert.Null(junosCommit);
		Assert.Null(panosCommit);
		Assert.Contains("commits nothing", xrCommit.Message, StringComparison.Ordinal);
		Assert.Contains("commits nothing", srlCommit.Message, StringComparison.Ordinal);
		Assert.Contains("CommitAfter", xrCommit.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit request for a platform without a commit model is refused by the pre-flight, for a commit-only call and for a push alike, with the code
	/// (<see cref="DeviceUnsupportedException"/>) and the message the session gives once it is logged in, so the refusal no longer needs a connection.
	/// </summary>
	/// <param name="deviceType">The device type without a commit model.</param>
	/// <param name="lineCount">The number of configuration lines (0 = a commit-only call).</param>
	[Theory]
	[InlineData("cisco_ios", 0)]
	[InlineData("cisco_ios", 1)]
	[InlineData("cisco_nxos", 0)]
	[InlineData("arista_eos", 1)]
	[InlineData("cisco_asa", 0)]
	[InlineData("huawei", 0)]
	[InlineData("frr", 0)]
	[InlineData("fortinet", 1)]
	[InlineData("linux", 0)]
	[InlineData("generic", 0)]
	[InlineData("terminal_server", 0)]
	public void ThrowIfConfigWouldNotPersist_CommitOnAPlatformWithoutACommitModel_IsUnsupportedWithTheSessionsMessage(string deviceType, int lineCount)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		string[] commands = lineCount == 0 ? [] : _lines;

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, commands, new ConfigOptions { CommitAfter = true }));

		// Assert
		Assert.False(driver.SupportsCommit);
		Assert.Equal($"Device type '{deviceType}' does not support commit.", failure.Message);
	}

	/// <summary>
	/// Verifies that a save on a platform whose commit is what persists is refused as unsupported (for a save-only call and for a push
	/// alike) instead of committing first and failing afterwards, with wording that fits the call.
	/// </summary>
	/// <param name="deviceType">The commit-model device type without a save command.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public void ThrowIfConfigWouldNotPersist_SaveWithoutASaveCommand_IsUnsupportedWithMatchingWording(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		ConfigOptions options = new() { SaveAfter = true, CommitAfter = true };

		// Act
		DeviceUnsupportedException saveOnly = Assert.Throws<DeviceUnsupportedException>(() => driver.ThrowIfConfigWouldNotPersist(deviceType, [], options));
		DeviceUnsupportedException push = Assert.Throws<DeviceUnsupportedException>(() => driver.ThrowIfConfigWouldNotPersist(deviceType, _lines, options));

		// Assert
		Assert.Contains("nothing to save", saveOnly.Message, StringComparison.Ordinal);
		Assert.Contains("Remove SaveAfter", push.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a save on a platform without a commit model and without a save command (<c>linux</c>, <c>endpoint_only</c>, <c>fortinet</c>, <c>generic</c>) is refused as
	/// unsupported too, with guidance that does not mention a commit, for a save-only call and for a push alike.
	/// </summary>
	/// <param name="deviceType">The device type without a save command.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("fortinet")]
	[InlineData("generic")]
	[InlineData("terminal_server")]
	public void ThrowIfConfigWouldNotPersist_SaveOnAPlatformWithoutASaveCommandOrACommit_IsUnsupportedWithGuidance(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		ConfigOptions options = new() { SaveAfter = true };

		// Act
		DeviceUnsupportedException saveOnly = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, [], options));
		DeviceUnsupportedException push = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, _lines, options));

		// Assert
		Assert.False(driver.RequiresCommitToPersist);
		Assert.Contains("Remove SaveAfter", saveOnly.Message, StringComparison.Ordinal);
		Assert.Contains("Remove SaveAfter", push.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, push.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("commit", push.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("set something", push.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that platforms that can save are still not refused: the rule is about the missing save command, not about the platform family.
	/// </summary>
	/// <param name="deviceType">A device type with a save command and no commit model.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	[InlineData("arista_eos")]
	[InlineData("huawei")]
	[InlineData("frr")]
	public void ThrowIfConfigWouldNotPersist_SaveOnAPlatformWithASaveCommand_IsAllowed(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		Exception? failure = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, _lines, new ConfigOptions { SaveAfter = true }));

		// Assert
		Assert.NotNull(driver.Platform.Save);
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies the argument guards.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithInvalidArguments_Throws()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_xr");

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, null!, _lines, new ConfigOptions()));
		Assert.Throws<ArgumentException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, " ", _lines, new ConfigOptions()));
		Assert.Throws<ArgumentNullException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "cisco_xr", null!, new ConfigOptions()));
		Assert.Throws<ArgumentNullException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "cisco_xr", _lines, null!));
	}

	#endregion

	private static Family FamilyOf(DeviceDriver driver) => driver switch
	{
		_ when driver.Platform.Name == "cisco_xr" => Family.CiscoXr,
		_ when driver.Platform.Name == "juniper_junos" => Family.Junos,
		_ when driver.Platform.Name == "paloalto_panos" => Family.PanOs,
		_ when driver.Platform.Name == "vyos" => Family.Vyos,
		_ when driver.Platform.Name == "huawei_vrpv8" => Family.HuaweiVrpv8,
		_ when driver.Platform.Name == "fortinet" => Family.NoCommitNoSave,
		_ when driver is GenericDriver || driver.Platform.Name is "linux" or "endpoint_only" => Family.NoCommitNoSave,
		_ when driver.Platform.Name == "nokia_srl" => Family.NokiaSrl,
		_ when driver.Platform.Name == "mikrotik_routeros" => Family.NoCommitNoSave,
		_ => Family.None,
	};

	// The rule, per family and independent of the driver flags.
	private static Expected ExpectedFor(Family family, int lineCount, bool exit, bool save, bool commit)
	{
		bool sessionScoped = family is Family.CiscoXr or Family.Vyos or Family.HuaweiVrpv8 or Family.NokiaSrl;
		bool hasSaveCommand = family is Family.None or Family.Vyos or Family.HuaweiVrpv8 or Family.NokiaSrl;

		// The options contradict each other on every platform (the table enters configuration mode, as the defaults do): the save would be sent from the configuration
		// prompt and still be reported as done. This is refused before any other rule.
		if (save && !exit)
		{
			return Expected.Unsupported;
		}

		// A save on a platform without a save command would apply (and commit) the change and then fail, whatever the platform's commit model.
		if (save && !hasSaveCommand)
		{
			return Expected.Unsupported;
		}

		// A platform without a commit model refuses a commit request itself, whatever else is asked: the session would refuse it only after it logged in.
		if (family is Family.None or Family.NoCommitNoSave)
		{
			return commit ? Expected.Unsupported : Expected.Allowed;
		}

		if (lineCount == 0)
		{
			// A commit-only call in a new session commits nothing when the candidate is session-scoped.
			return commit && sessionScoped ? Expected.Unsupported : Expected.Allowed;
		}

		if (commit)
		{
			return Expected.Allowed;
		}

		// Without a commit: a session-scoped candidate is lost whatever else is asked; a shared one stays pending, which is
		// allowed only as deliberate staging (neither leaving configuration mode nor saving).
		return sessionScoped || exit || save ? Expected.ConfigRejected : Expected.Allowed;
	}

	/// <summary>
	/// Verifies that the commit timeout accepts null, zero, and positive values, and that a negative one is rejected wherever the options are built.
	/// </summary>
	[Fact]
	public void ConfigOptions_CommitTimeout_IsValidatedNonNegative()
	{
		// Act
		ConfigOptions none = new();
		ConfigOptions zero = new() { CommitTimeout = TimeSpan.Zero };
		ConfigOptions positive = new() { CommitTimeout = TimeSpan.FromMinutes(5) };
		ConfigOptions copied = positive with { CommitAfter = true };

		// Assert
		Assert.Null(none.CommitTimeout);
		Assert.Equal(TimeSpan.Zero, zero.CommitTimeout);
		Assert.Equal(TimeSpan.FromMinutes(5), positive.CommitTimeout);
		Assert.Equal(TimeSpan.FromMinutes(5), copied.CommitTimeout);
		Assert.Throws<ArgumentOutOfRangeException>(() => new ConfigOptions { CommitTimeout = TimeSpan.FromSeconds(-1) });
		Assert.Throws<ArgumentOutOfRangeException>(() => positive with { CommitTimeout = TimeSpan.FromTicks(-1) });
	}
}
