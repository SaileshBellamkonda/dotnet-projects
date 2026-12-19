// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests verifying that every workflow input and result DTO survives a round trip through
/// <see cref="JsonPayloadSerializer"/> (the serializer the engine uses for workflow inputs and outputs, and for the
/// input a <c>ContinueAsNew</c> carries), keeps its documented defaults, and stays credential-free and bounded.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowDtoSerializationTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static readonly Regex _credentialMemberName = new("password|secret|key|passphrase|token|credential", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	// The members whose name matches the credential rule and that are not credentials: the service key of a target selects a credential domain (a routing key). The exemption names the
	// member, not its type, so a password or secret that is ever added to the same type is still caught.
	private static readonly HashSet<(Type Type, string Member)> _notCredentials = [(typeof(DeviceTargetV2), nameof(DeviceTargetV2.ServiceKey))];

	private static T RoundTrip<T>(T value) => (T)_serializer.Deserialize(_serializer.Serialize(value), typeof(T))!;

	private static DeviceTargetV2 Target(string name) => new(name, "10.0.0." + name.Length.ToString(CultureInfo.InvariantCulture), 2222, "cisco_ios", "prod-core", "ams", "edge") { Tags = new Dictionary<string, string> { ["env"] = "prod" } };

	private static FleetSummaryV2 Summary() => new(3, [
		new FleetDeviceEntryV2("r1", "Applied", Failed: false) { BeforeSha256 = new string('A', 64), AfterSha256 = new string('B', 64), Changed = true },
		new FleetDeviceEntryV2("r2", "Failed", Failed: true) { ErrorCode = DeviceErrorCodes.TIMEOUT },
	])
	{
		Succeeded = 1,
		Failed = 1,
		NotAttempted = 1,
		Aborted = true,
		AbortReason = "Too many failures.",
		WavesCompleted = 2,
	};

	#region Credential-free and shape rules

	/// <summary>
	/// Verifies that no workflow input or result, and no type reachable from one, has a member whose name suggests a credential; the target's service key (<see cref="DeviceTargetV2.ServiceKey"/>) is the only such name and it selects a credential domain, it is not a credential. Only that one member is exempt: the rest of <see cref="DeviceTargetV2"/> is checked like every other type. The probe result of the step contracts is out of scope because it carries public host key fingerprints.
	/// </summary>
	[Fact]
	public void WorkflowContracts_HaveNoCredentialMembers()
	{
		// Arrange
		List<Type> roots =
		[
			.. typeof(DeviceWaitInputV2).Assembly.GetExportedTypes().Where(static type => type.Name.EndsWith("InputV2", StringComparison.Ordinal)),
			typeof(DeviceRunResultV2),
			typeof(ConfigBackupResultV2),
			typeof(ConfigPushResultV2),
			typeof(FleetResultV2),
			typeof(FleetPushResultV2),
		];
		HashSet<Type> visited = [];
		List<string> violations = [];

		// Act
		foreach (Type root in roots)
		{
			Visit(root, root.Name, visited, violations, _notCredentials);
		}

		// Assert
		Assert.Contains(typeof(FleetPushInputV2), roots);
		Assert.Contains(typeof(DeviceTargetV2), visited); // The target is walked: an exemption of the whole type would skip it, and with it any credential member added to it later.
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the exemption is exactly one member and is still needed: without it the rule finds the service key of the target and nothing else, so a renamed or removed
	/// member cannot leave a stale exemption behind, and no other member of the target is exempt.
	/// </summary>
	[Fact]
	public void CredentialRule_WithoutTheExemption_FindsOnlyTheServiceKeyOfTheTarget()
	{
		// Arrange
		List<string> violations = [];

		// Act
		Visit(typeof(DeviceTargetV2), nameof(DeviceTargetV2), [], violations, []);

		// Assert
		Assert.Equal(["DeviceTargetV2.ServiceKey"], violations);
		Assert.Equal((typeof(DeviceTargetV2), "ServiceKey"), Assert.Single(_notCredentials));
	}

	/// <summary>
	/// Verifies that the exemption spares only the member it names: a type that has the same routing key and, next to it, a password is still reported for the password, also when it
	/// is reached through another type.
	/// </summary>
	[Fact]
	public void CredentialRule_WithAnExemptMemberBesideAPassword_ReportsOnlyThePassword()
	{
		// Arrange
		HashSet<(Type Type, string Member)> exemptions = [(typeof(SyntheticTarget), nameof(SyntheticTarget.ServiceKey))];
		List<string> violations = [];

		// Act
		Visit(typeof(SyntheticInput), nameof(SyntheticInput), [], violations, exemptions);

		// Assert
		Assert.Equal(["SyntheticInput.Target.Password"], violations);
	}

	// The request for keyed hashes is a bool: it asks the worker for a keyed hash and carries no key, which is the point of it. A member of another type that is named like a key is still reported.
	private static bool IsKeyedHashFlag(PropertyInfo property) => property.Name == "KeyedHash" && property.PropertyType == typeof(bool);

	/// <summary>
	/// Verifies that the rule lets the boolean request for keyed hashes through and still reports a member that could hold a key, whatever it is named after, so that the request can never grow a key unnoticed.
	/// </summary>
	[Fact]
	public void CredentialRule_AKeyedHashFlag_IsNotACredentialButAHashKeyIs()
	{
		// Arrange
		List<string> violations = [];

		// Act
		Visit(typeof(SyntheticKeyedRequest), nameof(SyntheticKeyedRequest), [], violations, []);

		// Assert
		Assert.Equal(["SyntheticKeyedRequest.HashKey"], violations);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its members are inspected, by reflection.")]
	private sealed record SyntheticKeyedRequest(bool KeyedHash, byte[] HashKey);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its members are inspected, by reflection.")]
	private sealed record SyntheticTarget(string Name, string? ServiceKey, string Password);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its members are inspected, by reflection.")]
	private sealed record SyntheticInput(SyntheticTarget Target);

	private static void Visit(Type type, string path, HashSet<Type> visited, List<string> violations, HashSet<(Type Type, string Member)> exemptions)
	{
		if (!visited.Add(type))
		{
			return;
		}

		foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static p => p.Name != "EqualityContract"))
		{
			if (_credentialMemberName.IsMatch(property.Name) && !IsKeyedHashFlag(property) && !exemptions.Contains((type, property.Name)))
			{
				violations.Add($"{path}.{property.Name}");
			}

			foreach (Type nested in Unwrap(property.PropertyType))
			{
				if (nested.Assembly == type.Assembly && !nested.IsEnum)
				{
					Visit(nested, $"{path}.{property.Name}", visited, violations, exemptions);
				}
			}
		}
	}

	private static IEnumerable<Type> Unwrap(Type type)
	{
		Type actual = Nullable.GetUnderlyingType(type) ?? type;
		yield return actual;
		if (actual.IsGenericType)
		{
			foreach (Type argument in actual.GetGenericArguments().SelectMany(Unwrap))
			{
				yield return argument;
			}
		}
	}

	/// <summary>
	/// Verifies that workflow inputs are not named like step requests, so they stay outside the credential rule that forbids requests from embedding a device target.
	/// </summary>
	[Fact]
	public void WorkflowInputs_AreNamedInputNotRequest()
	{
		// Act
		string[] inputs = [.. typeof(DeviceWaitInputV2).Assembly.GetExportedTypes()
			.Where(static type => type.Name.EndsWith("InputV2", StringComparison.Ordinal))
			.Select(static type => type.Name)
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"ConfigBackupInputV2",
				"ConfigPushInputV2",
				"DeviceRunInputV2",
				"DeviceWaitInputV2",
				"FleetBackupInputV2",
				"FleetPushInputV2",
				"FleetRunInputV2",
				"FleetScheduledBackupInputV2",
				"PortDownInputV2",
			],
			inputs);
	}

	#endregion

	#region Defaults

	/// <summary>
	/// Verifies the documented defaults of the fleet inputs: the parallelism, the failure budget, the continue-as-new interval, and the canary and pause of a push.
	/// </summary>
	[Fact]
	public void FleetInputs_HaveTheDocumentedDefaults()
	{
		// Arrange
		DeviceTargetV2[] targets = [Target("r1")];
		CommandRunSpecV2 spec = new(["show version"]);

		// Act
		FleetRunInputV2 run = new(targets, spec);
		FleetBackupInputV2 backup = new(targets);
		FleetPushInputV2 push = new(targets, new ConfigChangeV2(["x"]));

		// Assert
		Assert.Equal(10, run.MaxParallel);
		Assert.True(run.ContinueOnDeviceFailure);
		Assert.Equal(100, run.MaxFailurePercent);
		Assert.False(run.IncludeOutputs);
		Assert.Equal(200, run.ContinueAsNewEvery);
		Assert.Null(run.Progress);
		Assert.Equal([DeviceConfigSource.Running], backup.Sources);
		Assert.Empty(backup.PreviousHashes);
		Assert.Equal(1, push.CanaryCount);
		Assert.Equal(10, push.WaveSize);
		Assert.Equal(TimeSpan.FromSeconds(30), push.PauseBetweenWaves);
		Assert.Equal(0, push.MaxFailurePercent);
		Assert.Equal(200, push.ContinueAsNewEvery);
	}

	/// <summary>
	/// Verifies the documented defaults of a configuration change and of the retry, wait, and schedule inputs.
	/// </summary>
	[Fact]
	public void SingleDeviceInputs_HaveTheDocumentedDefaults()
	{
		// Act
		ConfigChangeV2 change = new(["x"]);
		DeviceRetryPolicyV2 retry = new();
		DeviceWaitInputV2 wait = new(Target("r1"));
		ConfigVerifyV2 verify = new(["show"], ["ok"]);
		FleetScheduledBackupInputV2 schedule = new([Target("r1")]);

		// Assert
		Assert.Equal(ConfigPushSaveMode.Save, change.SaveMode);
		Assert.True(change.BackupBeforeChange);
		Assert.True(change.CaptureAfterChange);
		Assert.Equal((3, TimeSpan.FromSeconds(5), 2.0, TimeSpan.FromMinutes(1)), (retry.MaxAttempts, retry.FirstInterval, retry.BackoffCoefficient, retry.MaxInterval));
		Assert.Equal((TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(10), 1.5, TimeSpan.FromMinutes(1)), (wait.Timeout, wait.Interval, wait.BackoffCoefficient, wait.MaxInterval));
		Assert.Equal((TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(5), 1.5, TimeSpan.FromSeconds(30)), (verify.Timeout, verify.Interval, verify.BackoffCoefficient, verify.MaxInterval));
		Assert.Equal(TimeSpan.FromDays(1), schedule.Interval);
		Assert.Null(schedule.MaxIterations);
		Assert.Equal(0, schedule.Iteration);
		Assert.Equal(200, schedule.ContinueAsNewEvery);
	}

	#endregion

	#region Round trips

	/// <summary>
	/// Verifies that the wait input round-trips with non-default values.
	/// </summary>
	[Fact]
	public void DeviceWaitInputV2_RoundTrips()
	{
		// Arrange
		DeviceWaitInputV2 input = new(Target("r1")) { Timeout = TimeSpan.FromMinutes(3), Interval = TimeSpan.FromSeconds(2), BackoffCoefficient = 2.5, MaxInterval = TimeSpan.FromSeconds(20) };

		// Act
		DeviceWaitInputV2 result = RoundTrip(input);

		// Assert
		Assert.Equal(input.Target, result.Target with { Tags = input.Target.Tags });
		Assert.Equal("prod-core", result.Target.ServiceKey);
		Assert.Equal(input.Timeout, result.Timeout);
		Assert.Equal(input.Interval, result.Interval);
		Assert.Equal(input.BackoffCoefficient, result.BackoffCoefficient);
		Assert.Equal(input.MaxInterval, result.MaxInterval);
	}

	/// <summary>
	/// Verifies that the single-device run input and result round-trip, including the command spec's flags and the wrapped batch.
	/// </summary>
	[Fact]
	public void DeviceRunInputAndResult_RoundTrip()
	{
		// Arrange
		DeviceRunInputV2 input = new(Target("r1"), new CommandRunSpecV2(["show version", "show clock"]) { Options = DeviceCommandOptions.SkipOutput | DeviceCommandOptions.ParseOutput, ReadTimeout = TimeSpan.FromSeconds(9), ErrorPattern = "% Invalid", StopOnError = false, Intent = DeviceCommandIntent.ReadOnly })
		{
			Retry = new DeviceRetryPolicyV2 { MaxAttempts = 5, FirstInterval = TimeSpan.FromSeconds(1) },
		};
		DeviceRunResultV2 output = new("r1", DeviceOutcome.Failed)
		{
			ErrorCode = DeviceErrorCodes.COMMAND_REJECTED,
			Error = "A command failed.",
			Commands = new DeviceCommandBatchResultV2([new DeviceCommandResultV2("show version", null, "r1#"), new DeviceCommandResultV2("show clock", ErrorCode: DeviceErrorCodes.COMMAND_REJECTED)], Completed: false),
		};

		// Act
		DeviceRunInputV2 inputResult = RoundTrip(input);
		DeviceRunResultV2 outputResult = RoundTrip(output);

		// Assert
		Assert.Equal(input.Spec.Commands, inputResult.Spec.Commands);
		Assert.Equal(input.Spec.Options, inputResult.Spec.Options);
		Assert.Equal(input.Spec.ReadTimeout, inputResult.Spec.ReadTimeout);
		Assert.Equal(input.Spec.ErrorPattern, inputResult.Spec.ErrorPattern);
		Assert.False(inputResult.Spec.StopOnError);
		Assert.Equal(DeviceCommandIntent.ReadOnly, inputResult.Spec.Intent);
		Assert.Equal(5, inputResult.Retry!.MaxAttempts);
		Assert.Equal(DeviceOutcome.Failed, outputResult.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, outputResult.ErrorCode);
		Assert.Equal(2, outputResult.Commands!.Results.Count);
		Assert.False(outputResult.Commands.Completed);
	}

	/// <summary>
	/// Verifies that a run input persisted without the read intent, as it was written before the member existed, loads as one that may change the device.
	/// </summary>
	[Fact]
	public void RunInputs_PersistedWithoutTheIntent_LoadAsMayChange()
	{
		// Act
		DeviceRunInputV2 device = (DeviceRunInputV2)_serializer.Deserialize("""{"target":{"name":"r1","host":"10.0.0.1"},"spec":{"commands":["show version"],"stopOnError":false}}""", typeof(DeviceRunInputV2))!;
		FleetRunInputV2 fleet = (FleetRunInputV2)_serializer.Deserialize("""{"targets":[{"name":"r1","host":"10.0.0.1"}],"spec":{"commands":["show clock"]}}""", typeof(FleetRunInputV2))!;

		// Assert
		Assert.Equal(["show version"], device.Spec.Commands);
		Assert.False(device.Spec.StopOnError);
		Assert.Equal(DeviceCommandIntent.MayChange, device.Spec.Intent);
		Assert.Equal(["show clock"], fleet.Spec.Commands);
		Assert.Equal(DeviceCommandIntent.MayChange, fleet.Spec.Intent);
	}

	/// <summary>
	/// Verifies that the backup input and result round-trip, including the source list and the snapshots.
	/// </summary>
	[Fact]
	public void ConfigBackupInputAndResult_RoundTrip()
	{
		// Arrange
		ConfigBackupInputV2 input = new(Target("r1")) { Sources = [DeviceConfigSource.Startup, DeviceConfigSource.Running], PreviousSha256 = new string('C', 64), IncludeText = true };
		ConfigBackupResultV2 output = new("r1", DeviceOutcome.Succeeded)
		{
			Sha256 = new string('D', 64),
			PreviousSha256 = input.PreviousSha256,
			Changed = true,
			Snapshots = [new ConfigBackupSnapshotV2(DeviceConfigSource.Startup, new string('D', 64)) { Length = 12, Truncated = true, Text = "hostname r1" }],
		};

		// Act
		ConfigBackupInputV2 inputResult = RoundTrip(input);
		ConfigBackupResultV2 outputResult = RoundTrip(output);

		// Assert
		Assert.Equal(input.Sources, inputResult.Sources);
		Assert.Equal(input.PreviousSha256, inputResult.PreviousSha256);
		Assert.True(inputResult.IncludeText);
		Assert.Equal(output.Sha256, outputResult.Sha256);
		Assert.True(outputResult.Changed);
		ConfigBackupSnapshotV2 snapshot = Assert.Single(outputResult.Snapshots);
		Assert.Equal((DeviceConfigSource.Startup, 12, true, "hostname r1"), (snapshot.Source, snapshot.Length, snapshot.Truncated, snapshot.Text));
	}

	/// <summary>
	/// Verifies that the fleet run, backup, and scheduled-backup inputs round-trip, including the previous-hash map and the carried progress.
	/// </summary>
	[Fact]
	public void FleetInputs_RoundTrip()
	{
		// Arrange
		FleetRunInputV2 run = new([Target("r1"), Target("r22")], new CommandRunSpecV2(["show version"]) { Intent = DeviceCommandIntent.ReadOnly }) { MaxParallel = 4, ContinueOnDeviceFailure = false, MaxFailurePercent = 30, IncludeOutputs = true, ContinueAsNewEvery = 50, Progress = Summary() };
		FleetBackupInputV2 backup = new([Target("r1")]) { Sources = [DeviceConfigSource.Startup], PreviousHashes = new Dictionary<string, string> { ["r1"] = "AA", ["r2"] = "BB" }, MaxParallel = 3, Progress = Summary() };
		FleetScheduledBackupInputV2 scheduled = new([Target("r1")]) { Interval = TimeSpan.FromHours(6), MaxIterations = 4, Iteration = 2, PreviousHashes = new Dictionary<string, string> { ["r1"] = "AA" }, ContinueAsNewEvery = 9 };

		// Act
		FleetRunInputV2 runResult = RoundTrip(run);
		FleetBackupInputV2 backupResult = RoundTrip(backup);
		FleetScheduledBackupInputV2 scheduledResult = RoundTrip(scheduled);

		// Assert
		Assert.Equal(2, runResult.Targets.Count);
		Assert.Equal(DeviceCommandIntent.ReadOnly, runResult.Spec.Intent);
		Assert.Equal((4, false, 30, true, 50), (runResult.MaxParallel, runResult.ContinueOnDeviceFailure, runResult.MaxFailurePercent, runResult.IncludeOutputs, runResult.ContinueAsNewEvery));
		Assert.Equal(3, runResult.Progress!.Total);
		Assert.Equal(2, runResult.Progress.Devices.Count);
		Assert.Equal(new Dictionary<string, string> { ["r1"] = "AA", ["r2"] = "BB" }, backupResult.PreviousHashes);
		Assert.Equal([DeviceConfigSource.Startup], backupResult.Sources);
		Assert.Equal((TimeSpan.FromHours(6), 4, 2, 9), (scheduledResult.Interval, scheduledResult.MaxIterations, scheduledResult.Iteration, scheduledResult.ContinueAsNewEvery));
		Assert.Equal("AA", scheduledResult.PreviousHashes["r1"]);
	}

	/// <summary>
	/// Verifies that the push change, input, and result round-trip with every option set.
	/// </summary>
	[Fact]
	public void ConfigPushDtos_RoundTrip()
	{
		// Arrange
		ConfigChangeV2 change = new(["ntp server 10.0.0.1", "ntp server 10.0.0.2"])
		{
			Guard = new DeviceConfigGuardV2("show running-config", "ntp server", "hostname"),
			Verify = new ConfigVerifyV2(["show ntp"], ["10\\.0\\.0\\.1"]) { ForbidPatterns = ["unsynchronized"], Timeout = TimeSpan.FromSeconds(90), Interval = TimeSpan.FromSeconds(3), BackoffCoefficient = 2.0, MaxInterval = TimeSpan.FromSeconds(20), ReadTimeout = TimeSpan.FromSeconds(7) },
			RollbackCommands = ["no ntp server 10.0.0.1"],
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			ErrorPattern = "% Invalid",
			ReadTimeout = TimeSpan.FromSeconds(11),
		};
		ConfigPushInputV2 input = new(Target("r1"), change) { Retry = new DeviceRetryPolicyV2 { MaxAttempts = 2 } };
		ConfigPushResultV2 output = new("r1", ConfigPushOutcome.RolledBack) { ErrorCode = DeviceErrorCodes.VERIFY_FAILED, Error = "Verification did not pass.", BeforeSha256 = "AA", AfterSha256 = "AA", ChangeApplied = false, Saved = false, RollbackAttempted = true, VerifyAttempts = 5 };

		// Act
		ConfigPushInputV2 inputResult = RoundTrip(input);
		ConfigPushResultV2 outputResult = RoundTrip(output);

		// Assert
		ConfigChangeV2 changeResult = inputResult.Change;
		Assert.Equal(change.Commands, changeResult.Commands);
		Assert.Equal(change.Guard, changeResult.Guard);
		Assert.Equal(change.Verify!.ExpectPatterns, changeResult.Verify!.ExpectPatterns);
		Assert.Equal(change.Verify.ForbidPatterns, changeResult.Verify.ForbidPatterns);
		Assert.Equal((change.Verify.Timeout, change.Verify.Interval, change.Verify.BackoffCoefficient, change.Verify.MaxInterval, change.Verify.ReadTimeout), (changeResult.Verify.Timeout, changeResult.Verify.Interval, changeResult.Verify.BackoffCoefficient, changeResult.Verify.MaxInterval, changeResult.Verify.ReadTimeout));
		Assert.Equal(change.RollbackCommands, changeResult.RollbackCommands);
		Assert.Equal((ConfigPushSaveMode.None, false, false, "% Invalid", TimeSpan.FromSeconds(11)), (changeResult.SaveMode, changeResult.BackupBeforeChange, changeResult.CaptureAfterChange, changeResult.ErrorPattern, changeResult.ReadTimeout));
		Assert.Equal(2, inputResult.Retry!.MaxAttempts);
		Assert.Equal(ConfigPushOutcome.RolledBack, outputResult.Outcome);
		Assert.Equal((DeviceErrorCodes.VERIFY_FAILED, "AA", "AA", false, false, true, 5), (outputResult.ErrorCode, outputResult.BeforeSha256, outputResult.AfterSha256, outputResult.ChangeApplied, outputResult.Saved, outputResult.RollbackAttempted, outputResult.VerifyAttempts));
	}

	/// <summary>
	/// Verifies that the fleet push input, summary, and results round-trip, including entries with optional members.
	/// </summary>
	[Fact]
	public void FleetPushDtos_RoundTrip()
	{
		// Arrange
		FleetPushInputV2 input = new([Target("r1"), Target("r22")], new ConfigChangeV2(["x"])) { CanaryCount = 2, WaveSize = 5, PauseBetweenWaves = TimeSpan.FromMinutes(2), MaxFailurePercent = 10, ContinueAsNewEvery = 7, Progress = Summary() };
		FleetPushResultV2 output = new(Summary(), CanaryHalted: true);
		FleetResultV2 plain = new(Summary());

		// Act
		FleetPushInputV2 inputResult = RoundTrip(input);
		FleetPushResultV2 outputResult = RoundTrip(output);
		FleetResultV2 plainResult = RoundTrip(plain);

		// Assert
		Assert.Equal((2, 5, TimeSpan.FromMinutes(2), 10, 7), (inputResult.CanaryCount, inputResult.WaveSize, inputResult.PauseBetweenWaves, inputResult.MaxFailurePercent, inputResult.ContinueAsNewEvery));
		Assert.Equal(2, inputResult.Progress!.Devices.Count);
		Assert.True(outputResult.CanaryHalted);
		FleetSummaryV2 summary = outputResult.Summary;
		Assert.Equal((3, 1, 1, 1, true, "Too many failures.", 2), (summary.Total, summary.Succeeded, summary.Failed, summary.NotAttempted, summary.Aborted, summary.AbortReason, summary.WavesCompleted));
		Assert.Equal(new FleetDeviceEntryV2("r1", "Applied", false) { BeforeSha256 = new string('A', 64), AfterSha256 = new string('B', 64), Changed = true }, summary.Devices[0]);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, summary.Devices[1].ErrorCode);
		Assert.Null(summary.Devices[1].Changed);
		Assert.Equal(2, plainResult.Summary.Devices.Count);
	}

	/// <summary>
	/// Verifies that the request for backup text and the text and uncertain flag of a fleet entry round-trip, on the fleet backup and the scheduled backup input and on the entry.
	/// </summary>
	[Fact]
	public void FleetBackupText_AndTheUncertainFlag_RoundTrip()
	{
		// Arrange
		FleetBackupInputV2 backup = new([Target("r1")]) { IncludeText = true };
		FleetScheduledBackupInputV2 scheduled = new([Target("r1")]) { IncludeText = true };
		FleetDeviceEntryV2 entry = new("r1", "Unknown", Failed: true) { Text = "hostname r1", Uncertain = true };

		// Act
		FleetBackupInputV2 backupResult = RoundTrip(backup);
		FleetScheduledBackupInputV2 scheduledResult = RoundTrip(scheduled);
		FleetDeviceEntryV2 entryResult = RoundTrip(entry);

		// Assert
		Assert.True(backupResult.IncludeText);
		Assert.True(scheduledResult.IncludeText);
		Assert.Equal("hostname r1", entryResult.Text);
		Assert.True(entryResult.Uncertain);
	}

	/// <summary>
	/// Verifies that a fleet input and an entry stored before the new members existed load with the text switched off, no text and no uncertain flag, so a history written by an earlier alpha replays.
	/// </summary>
	[Fact]
	public void FleetBackupText_PersistedWithoutTheNewMembers_LoadsWithTheDefaults()
	{
		// Act
		FleetBackupInputV2 backup = (FleetBackupInputV2)_serializer.Deserialize("""{"targets":[{"name":"r1","host":"10.0.0.1"}]}""", typeof(FleetBackupInputV2))!;
		FleetScheduledBackupInputV2 scheduled = (FleetScheduledBackupInputV2)_serializer.Deserialize("""{"targets":[{"name":"r1","host":"10.0.0.1"}]}""", typeof(FleetScheduledBackupInputV2))!;
		FleetDeviceEntryV2 entry = (FleetDeviceEntryV2)_serializer.Deserialize("""{"name":"r1","outcome":"Failed","failed":true,"errorCode":"Timeout"}""", typeof(FleetDeviceEntryV2))!;

		// Assert
		Assert.False(backup.IncludeText);
		Assert.False(scheduled.IncludeText);
		Assert.Null(entry.Text);
		Assert.False(entry.Uncertain);
	}

	/// <summary>
	/// Verifies that the request for keyed hashes and the flag that says the hashes are keyed round-trip on every record that carries them, and that a record stored before the members existed loads with the
	/// flag off. The flag is a bool and the records carry no key member at all.
	/// </summary>
	[Fact]
	public void KeyedHash_Flags_RoundTripAndDefaultToOff()
	{
		// Arrange
		ConfigBackupInputV2 backup = new(Target("r1")) { KeyedHash = true };
		ConfigBackupResultV2 backupResult = new("r1", DeviceOutcome.Succeeded) { KeyedHash = true };
		FleetBackupInputV2 fleet = new([Target("r1")]) { KeyedHash = true };
		FleetScheduledBackupInputV2 scheduled = new([Target("r1")]) { KeyedHash = true };
		FleetDeviceEntryV2 entry = new("r1", "Succeeded", Failed: false) { KeyedHash = true };
		DeviceGetConfigRequestV2 read = new() { KeyedHash = true };
		DeviceConfigSnapshotV2 snapshot = new("hostname r1", "AB") { KeyedHash = true };

		// Act & Assert
		Assert.True(RoundTrip(backup).KeyedHash);
		Assert.True(RoundTrip(backupResult).KeyedHash);
		Assert.True(RoundTrip(fleet).KeyedHash);
		Assert.True(RoundTrip(scheduled).KeyedHash);
		Assert.True(RoundTrip(entry).KeyedHash);
		Assert.True(RoundTrip(read).KeyedHash);
		Assert.True(RoundTrip(snapshot).KeyedHash);
		Assert.False(((ConfigBackupInputV2)_serializer.Deserialize("""{"target":{"name":"r1","host":"10.0.0.1"}}""", typeof(ConfigBackupInputV2))!).KeyedHash);
		Assert.False(((FleetBackupInputV2)_serializer.Deserialize("""{"targets":[{"name":"r1","host":"10.0.0.1"}]}""", typeof(FleetBackupInputV2))!).KeyedHash);
		Assert.False(((FleetDeviceEntryV2)_serializer.Deserialize("""{"name":"r1","outcome":"Succeeded","failed":false}""", typeof(FleetDeviceEntryV2))!).KeyedHash);
		Assert.False(((DeviceConfigSnapshotV2)_serializer.Deserialize("""{"text":"x","sha256":"AB"}""", typeof(DeviceConfigSnapshotV2))!).KeyedHash);
	}

	/// <summary>
	/// Verifies that the input a workflow hands to <c>ContinueAsNew</c> (the same input with progress attached) survives the round trip, with the target list and settings intact.
	/// </summary>
	[Fact]
	public void ContinueAsNewInput_WithProgress_RoundTrips()
	{
		// Arrange
		FleetPushInputV2 original = new([Target("r1"), Target("r2"), Target("r3")], new ConfigChangeV2(["x"]) { RollbackCommands = ["y"] }) { WaveSize = 2 };
		FleetPushInputV2 continued = original with { Progress = Summary() };

		// Act
		FleetPushInputV2 result = RoundTrip(continued);

		// Assert
		Assert.Equal(3, result.Targets.Count);
		Assert.Equal(2, result.WaveSize);
		Assert.Equal(["y"], result.Change.RollbackCommands);
		Assert.Equal(2, result.Progress!.Devices.Count);
	}

	/// <summary>
	/// Verifies the bound on what a fleet carries through continue-as-new: a full-size fleet with hashes on every entry serializes to a payload well under a quarter of a megabyte.
	/// </summary>
	[Fact]
	public void ContinueAsNewInput_ForAMaximumFleet_StaysBounded()
	{
		// Arrange
		int total = NetTillerWorkflowConstants.MAX_FLEET_TARGETS;
		DeviceTargetV2[] targets = [.. Enumerable.Range(1, total).Select(static index => new DeviceTargetV2("edge-router-" + index.ToString(CultureInfo.InvariantCulture), "10.1." + (index / 250).ToString(CultureInfo.InvariantCulture) + "." + (index % 250).ToString(CultureInfo.InvariantCulture), ServiceKey: "prod-core"))];
		FleetDeviceEntryV2[] entries = [.. targets.Select(static target => new FleetDeviceEntryV2(target.Name, "Applied", Failed: false) { BeforeSha256 = new string('A', 64), AfterSha256 = new string('B', 64) })];
		FleetPushInputV2 input = new(targets, new ConfigChangeV2(["ntp server 10.0.0.1"]) { RollbackCommands = ["no ntp server 10.0.0.1"] }) { Progress = new FleetSummaryV2(total, entries) };

		// Act
		int size = _serializer.Serialize(input)!.Length;

		// Assert
		Assert.InRange(size, 1, 256 * 1024);
	}

	#endregion
}
