// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

public sealed partial class DeviceDtoSerializationTests
{
	#region Results

	/// <summary>
	/// Verifies that <see cref="DeviceCommandResultV2"/> round-trips with parsed records, including list values.
	/// </summary>
	[Fact]
	public void DeviceCommandResultV2_WithParsedRecords_RoundTrips()
	{
		// Arrange
		DeviceCommandResultV2 result = new(
			"show ip interface brief",
			Output: null,
			Prompt: "r1#",
			OutputTruncated: false,
			Parsed:
			[
				new DeviceParsedRecordV2(
					new Dictionary<string, string> { ["INTERFACE"] = "Gi0/1", ["STATUS"] = "up" },
					new Dictionary<string, List<string>> { ["ADDRESSES"] = ["10.0.0.1", "10.0.0.2"] }),
			],
			ErrorCode: null,
			Error: null,
			Duration: TimeSpan.FromMilliseconds(420));

		// Act
		DeviceCommandResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.True(roundTripped.IsSuccess());
		Assert.Null(roundTripped.Output);
		Assert.Equal("r1#", roundTripped.Prompt);
		Assert.Equal(result.Duration, roundTripped.Duration);
		DeviceParsedRecordV2 record = Assert.Single(roundTripped.Parsed!);
		Assert.Equal("Gi0/1", record.Values["INTERFACE"]);
		Assert.Equal(["10.0.0.1", "10.0.0.2"], record.ListValues["ADDRESSES"]);
	}

	/// <summary>
	/// Verifies that a failed <see cref="DeviceCommandResultV2"/> keeps its error code and is not a success.
	/// </summary>
	[Fact]
	public void DeviceCommandResultV2_WithErrorCode_RoundTripsAsFailure()
	{
		// Arrange
		DeviceCommandResultV2 result = new("bogus", "% Invalid input", OutputTruncated: true, ErrorCode: DeviceErrorCodes.COMMAND_REJECTED, Error: "rejected");

		// Act
		DeviceCommandResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.False(roundTripped.IsSuccess());
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, roundTripped.ErrorCode);
		Assert.True(roundTripped.OutputTruncated);
		Assert.Equal("% Invalid input", roundTripped.Output);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandBatchResultV2"/> round-trips its nested results and aggregate flags.
	/// </summary>
	[Fact]
	public void DeviceCommandBatchResultV2_RoundTrips()
	{
		// Arrange
		DeviceCommandBatchResultV2 result = new(
			[
				new DeviceCommandResultV2("cmd1", "ok"),
				new DeviceCommandResultV2("cmd2", "bad", ErrorCode: DeviceErrorCodes.COMMAND_REJECTED),
			],
			Completed: false,
			Duration: TimeSpan.FromSeconds(3));

		// Act
		DeviceCommandBatchResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.Equal(2, roundTripped.Results.Count);
		Assert.Equal("cmd1", roundTripped.Results[0].Command);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, roundTripped.Results[1].ErrorCode);
		Assert.False(roundTripped.Completed);
		Assert.False(roundTripped.AllSucceeded());
		Assert.Equal(TimeSpan.FromSeconds(3), roundTripped.Duration);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandBatchResultV2.AllSucceeded"/> is <see langword="true"/> only for a completed, clean sequence.
	/// </summary>
	[Fact]
	public void DeviceCommandBatchResultV2_AllSucceeded_RequiresCompletedAndClean()
	{
		// Arrange
		DeviceCommandResultV2[] clean = [new("a", "x"), new("b", "y")];

		// Act and Assert
		Assert.True(new DeviceCommandBatchResultV2(clean, true).AllSucceeded());
		Assert.False(new DeviceCommandBatchResultV2(clean, false).AllSucceeded());
	}

	/// <summary>
	/// Verifies that <see cref="DeviceProbeResultV2"/> round-trips a successful and a failed probe.
	/// </summary>
	[Fact]
	public void DeviceProbeResultV2_RoundTrips()
	{
		// Arrange
		DeviceProbeResultV2 connected = new(true, "r1.example.net", 22, "cisco_ios", "r1#", "SSH-2.0-Cisco-1.25", "ssh-ed25519", "abc123", Duration: TimeSpan.FromMilliseconds(80));
		DeviceProbeResultV2 failed = new(false, "r2.example.net", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED, Error: "rejected");

		// Act
		DeviceProbeResultV2 connectedRoundTrip = RoundTrip(connected);
		DeviceProbeResultV2 failedRoundTrip = RoundTrip(failed);

		// Assert
		Assert.True(connectedRoundTrip.Connected);
		Assert.Equal("abc123", connectedRoundTrip.HostKeyFingerprintSha256);
		Assert.Equal("r1#", connectedRoundTrip.Prompt);
		Assert.Null(connectedRoundTrip.ErrorCode);
		Assert.False(failedRoundTrip.Connected);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, failedRoundTrip.ErrorCode);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceDetectResultV2"/> round-trips a successful detection (with ranked candidates) and a
	/// failed one.
	/// </summary>
	[Fact]
	public void DeviceDetectResultV2_RoundTrips()
	{
		// Arrange
		DeviceDetectResultV2 connected = new(
			true,
			"r1.example.net",
			22,
			BestMatch: "cisco_ios",
			BestAccuracy: 95,
			Candidates: [new DeviceTypeCandidateV2("cisco_ios", 95), new DeviceTypeCandidateV2("linux", 0)],
			Duration: TimeSpan.FromMilliseconds(450));
		DeviceDetectResultV2 failed = new(false, "r2.example.net", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED, Error: "rejected");

		// Act
		DeviceDetectResultV2 connectedRoundTrip = RoundTrip(connected);
		DeviceDetectResultV2 failedRoundTrip = RoundTrip(failed);

		// Assert
		Assert.True(connectedRoundTrip.Connected);
		Assert.Equal("cisco_ios", connectedRoundTrip.BestMatch);
		Assert.Equal(95, connectedRoundTrip.BestAccuracy);
		Assert.Equal(connected.Candidates, connectedRoundTrip.Candidates);
		Assert.Null(connectedRoundTrip.ErrorCode);
		Assert.False(failedRoundTrip.Connected);
		Assert.Null(failedRoundTrip.BestMatch);
		Assert.Equal(0, failedRoundTrip.BestAccuracy);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, failedRoundTrip.ErrorCode);
	}

	/// <summary>
	/// Verifies that <see cref="PortProfileRequestV2"/> round-trips its override, and that it names no credential: the request carries the connection override only.
	/// </summary>
	[Fact]
	public void PortProfileRequestV2_RoundTrips()
	{
		// Arrange
		PortProfileRequestV2 request = new(new DeviceConnectionOverrideV2("sw1.example.net", 830, "cisco_ios"));

		// Act
		PortProfileRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Connection, result.Connection);
		Assert.Null(RoundTrip(new PortProfileRequestV2()).Connection);
	}

	/// <summary>
	/// Verifies that <see cref="PortProfileResultV2"/> round-trips a profile with every member (the lists, the name pattern, the flags and the excluded device types) and a result that carries no profile, which is
	/// the answer for a platform without one and stays distinct from an empty profile.
	/// </summary>
	[Fact]
	public void PortProfileResultV2_RoundTrips()
	{
		// Arrange
		PortProfileV2 profile = new(
			StatusCommand: "show interfaces {interface}",
			DiagnosticCommands: ["show interfaces {interface}", "show interfaces {interface} status"],
			ShutdownCommands: ["interface {interface}", "shutdown"],
			NoShutdownCommands: ["interface {interface}", "no shutdown"],
			AdminDownPatterns: ["administratively down"],
			OperUpPatterns: ["line protocol is up"],
			ErrDisabledPatterns: ["err-disabled"],
			NotFoundPatterns: ["Invalid input"])
		{
			OperDownPatterns = ["line protocol is down"],
			ManagementInterfacePatterns = ["^mgmt0$"],
			NamePattern = @"^(?<name>\S+) is ",
			CommitAfter = true,
			SharedCandidate = true,
			RequiresExplicitAllow = true,
			SupportsRemediation = false,
			ExceptDeviceTypes = ["cisco_ioswlc"],
		};

		// Act
		PortProfileResultV2 withProfile = RoundTrip(new PortProfileResultV2(profile));
		PortProfileResultV2 withoutProfile = RoundTrip(new PortProfileResultV2());

		// Assert
		Assert.NotNull(withProfile.Profile);
		Assert.Equal(_serializer.Serialize(profile), _serializer.Serialize(withProfile.Profile));
		Assert.Equal(profile.DiagnosticCommands, withProfile.Profile.DiagnosticCommands);
		Assert.Equal(profile.OperDownPatterns, withProfile.Profile.OperDownPatterns);
		Assert.Equal(profile.NamePattern, withProfile.Profile.NamePattern);
		Assert.Equal(profile.ExceptDeviceTypes, withProfile.Profile.ExceptDeviceTypes);
		Assert.True(withProfile.Profile.CommitAfter);
		Assert.True(withProfile.Profile.SharedCandidate);
		Assert.True(withProfile.Profile.RequiresExplicitAllow);
		Assert.False(withProfile.Profile.SupportsRemediation);
		Assert.Null(withoutProfile.Profile);
	}

	/// <summary>
	/// Verifies that the members a profile leaves out take their defaults when the recorded data is read (a profile of an earlier shape, or one a plugin wrote by hand): no link-down pattern, no management pattern, no name
	/// pattern, no flag set, and remediation trusted.
	/// </summary>
	[Fact]
	public void PortProfileV2_WithOnlyTheRequiredMembers_ReadsTheDefaults()
	{
		// Arrange
		const string RECORDED = """{"statusCommand":"show port {interface}","diagnosticCommands":["show port {interface}"],"shutdownCommands":[],"noShutdownCommands":[],"adminDownPatterns":[],"operUpPatterns":[],"errDisabledPatterns":[],"notFoundPatterns":[]}""";

		// Act
		PortProfileV2 profile = (PortProfileV2)_serializer.Deserialize(RECORDED, typeof(PortProfileV2))!;

		// Assert
		Assert.Equal("show port {interface}", profile.StatusCommand);
		Assert.Empty(profile.OperDownPatterns);
		Assert.Empty(profile.ManagementInterfacePatterns);
		Assert.Empty(profile.ExceptDeviceTypes);
		Assert.Null(profile.NamePattern);
		Assert.False(profile.CommitAfter);
		Assert.False(profile.SharedCandidate);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
	}

	/// <summary>
	/// Verifies that a profile is plain data: every member is a string, a flag or a list of strings, so that nothing the history cannot hold (a delegate, a compiled expression) is ever part of it.
	/// </summary>
	[Fact]
	public void PortProfileV2_HoldsOnlyStringsFlagsAndListsOfStrings()
	{
		// Act
		Type[] memberTypes = [.. typeof(PortProfileV2).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.Name != "EqualityContract").Select(static property => property.PropertyType)];

		// Assert
		Assert.NotEmpty(memberTypes);
		Assert.All(memberTypes, static type => Assert.True(type == typeof(string) || type == typeof(bool) || type == typeof(IReadOnlyList<string>), type.ToString()));
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigResultV2"/> round-trips every member.
	/// </summary>
	[Fact]
	public void DeviceConfigResultV2_RoundTrips()
	{
		// Arrange
		DeviceConfigResultV2 result = new(
			Applied: false,
			Skipped: true,
			ErrorDetected: true,
			ErrorLine: "bogus command",
			Output: "% Invalid input",
			OutputTruncated: true,
			Saved: true,
			Committed: true,
			RolledBack: true,
			RollbackError: "line rejected",
			Duration: TimeSpan.FromSeconds(2))
		{
			RetainedLineCount = 0,
		};

		// Act
		DeviceConfigResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.False(roundTripped.Applied);
		Assert.True(roundTripped.Skipped);
		Assert.True(roundTripped.ErrorDetected);
		Assert.Equal("bogus command", roundTripped.ErrorLine);
		Assert.Equal("% Invalid input", roundTripped.Output);
		Assert.True(roundTripped.OutputTruncated);
		Assert.True(roundTripped.Saved);
		Assert.True(roundTripped.Committed);
		Assert.True(roundTripped.RolledBack);
		Assert.Equal("line rejected", roundTripped.RollbackError);
		Assert.Equal(TimeSpan.FromSeconds(2), roundTripped.Duration);
		Assert.Equal(0, roundTripped.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that the retained line count is additive: a result without it (a worker that predates it, or a push that was not rejected at a line) reads as
	/// <see langword="null"/>, which is not <c>0</c>, and a payload that a worker of the first release wrote (no such member) still deserializes.
	/// </summary>
	[Fact]
	public void DeviceConfigResultV2_WithoutARetainedLineCount_ReadsAsUnknown()
	{
		// Arrange
		DeviceConfigResultV2 legacy = (DeviceConfigResultV2)_serializer.Deserialize("""{"applied":false,"errorDetected":true,"linesSent":3}""", typeof(DeviceConfigResultV2))!;

		// Act
		DeviceConfigResultV2 roundTripped = RoundTrip(new DeviceConfigResultV2(Applied: true));

		// Assert
		Assert.Null(roundTripped.RetainedLineCount);
		Assert.Null(legacy.RetainedLineCount);
		Assert.Equal(3, legacy.LinesSent);
		Assert.True(legacy.ErrorDetected);
	}

	/// <summary>
	/// Verifies that the discard flag is the next unused bit of <see cref="DeviceConfigOptions"/> (a persisted value never changes meaning), that it combines with the other flags,
	/// and that a request that predates it (no such bit) deserializes without it.
	/// </summary>
	[Fact]
	public void DeviceConfigOptions_DiscardCandidateOnError_IsTheNextBitAndAdditive()
	{
		// Arrange
		DeviceConfigOptions[] flags = [.. Enum.GetValues<DeviceConfigOptions>().Where(static value => value != DeviceConfigOptions.None)];

		// Act: 48 = SaveAfter (1<<4) | CommitAfter (1<<5), the numeric form a legacy payload (or one from before the
		// string-enum wire format) would carry -- System.Text.Json's enum converter accepts a bare number for a
		// flags enum even with JsonStringEnumConverter registered, so this still round-trips like the typeless converter of the Durable Task layer did.
		DeviceConfigRequestV2 legacy = (DeviceConfigRequestV2)_serializer.Deserialize("""{"commands":["a"],"options":48}""", typeof(DeviceConfigRequestV2))!;

		// Assert
		Assert.Equal(1 << 7, (int)DeviceConfigOptions.DiscardCandidateOnError);
		Assert.Equal(flags.Length, flags.Select(static value => (int)value).Distinct().Count());
		Assert.All(flags, static value => Assert.Equal(1, int.PopCount((int)value)));
		Assert.Equal(DeviceConfigOptions.SaveAfter | DeviceConfigOptions.CommitAfter, legacy.Options);
		Assert.False(legacy.Options.HasFlag(DeviceConfigOptions.DiscardCandidateOnError));
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigSnapshotV2"/> round-trips, including non-default flag values.
	/// </summary>
	[Fact]
	public void DeviceConfigSnapshotV2_RoundTrips()
	{
		// Arrange
		DeviceConfigSnapshotV2 snapshot = new(
			"hostname r1",
			new string('a', 64),
			DeviceConfigSource.Startup,
			Redacted: false,
			Truncated: true,
			Length: 12_345,
			Duration: TimeSpan.FromSeconds(1));

		// Act
		DeviceConfigSnapshotV2 roundTripped = RoundTrip(snapshot);

		// Assert
		Assert.Equal("hostname r1", roundTripped.Text);
		Assert.Equal(new string('a', 64), roundTripped.Sha256);
		Assert.Equal(DeviceConfigSource.Startup, roundTripped.Source);
		Assert.False(roundTripped.Redacted);
		Assert.True(roundTripped.Truncated);
		Assert.Equal(12_345, roundTripped.Length);
	}

	/// <summary>
	/// Verifies that the save and commit results round-trip.
	/// </summary>
	[Fact]
	public void DeviceConfigSaveAndCommitResultsV2_RoundTrip()
	{
		// Act
		DeviceConfigSaveResultV2 saved = RoundTrip(new DeviceConfigSaveResultV2(true, TimeSpan.FromSeconds(4)));
		DeviceConfigCommitResultV2 committed = RoundTrip(new DeviceConfigCommitResultV2(true, TimeSpan.FromSeconds(5)));

		// Assert
		Assert.True(saved.Saved);
		Assert.Equal(TimeSpan.FromSeconds(4), saved.Duration);
		Assert.True(committed.Committed);
		Assert.Equal(TimeSpan.FromSeconds(5), committed.Duration);
	}

	/// <summary>
	/// Verifies that the <c>AdditionalData</c> bag a step puts in its result is restored on read (as <see cref="JsonElement"/> values), so it reaches the workflow, and that an input with no
	/// entries reads back with an empty bag.
	/// </summary>
	[Fact]
	public void DeviceDtos_RoundTripTheAdditionalDataBag()
	{
		// Arrange
		DeviceConfigSaveResultV2 saved = new(true, TimeSpan.FromSeconds(4));
		saved.AdditionalData["attempts"] = 2;
		saved.AdditionalData["note"] = "retried once";

		// Act
		DeviceConfigSaveResultV2 savedBack = RoundTrip(saved);
		DeviceConfigCommitRequestV2 commitBack = RoundTrip(new DeviceConfigCommitRequestV2());

		// Assert
		Assert.True(savedBack.Saved);
		Assert.Equal(2, Assert.IsType<JsonElement>(savedBack.AdditionalData["attempts"]).GetInt32());
		Assert.Equal("retried once", Assert.IsType<JsonElement>(savedBack.AdditionalData["note"]).GetString());
		Assert.NotNull(commitBack.AdditionalData);
		Assert.Empty(commitBack.AdditionalData);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceFileTransferResultV2"/> round-trips.
	/// </summary>
	[Fact]
	public void DeviceFileTransferResultV2_RoundTrips()
	{
		// Arrange
		DeviceFileTransferResultV2 result = new("flash:/image.bin", "images/image.bin", 4096, "deadbeef", Verified: true, Skipped: true, Duration: TimeSpan.FromSeconds(9));

		// Act
		DeviceFileTransferResultV2 roundTripped = RoundTrip(result);

		// Assert
		Assert.Equal(result.RemotePath, roundTripped.RemotePath);
		Assert.Equal(result.LocalPath, roundTripped.LocalPath);
		Assert.Equal(4096, roundTripped.ByteCount);
		Assert.Equal("deadbeef", roundTripped.Sha256);
		Assert.True(roundTripped.Verified);
		Assert.True(roundTripped.Skipped);
	}

	#endregion
}
