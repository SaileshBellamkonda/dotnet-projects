// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.DTFx;

public sealed partial class DeviceDtoSerializationTests
{
	#region Shared

	/// <summary>
	/// Verifies that <see cref="DeviceTargetV2"/> round-trips, including its tags.
	/// </summary>
	[Fact]
	public void DeviceTargetV2_RoundTrips()
	{
		// Arrange
		DeviceTargetV2 target = new("r1", "10.0.0.1", 830, "juniper_junos", "prod-core", "fra1", "edge")
		{
			Tags = new Dictionary<string, string> { ["owner"] = "netops", ["tier"] = "1" },
		};

		// Act
		DeviceTargetV2 result = RoundTrip(target);

		// Assert
		Assert.Equal("r1", result.Name);
		Assert.Equal("10.0.0.1", result.Host);
		Assert.Equal(830, result.Port);
		Assert.Equal("juniper_junos", result.DeviceType);
		Assert.Equal("prod-core", result.ServiceKey);
		Assert.Equal("fra1", result.Site);
		Assert.Equal("edge", result.Role);
		Assert.Equal("netops", result.Tags["owner"]);
		Assert.Equal("1", result.Tags["tier"]);
	}

	/// <summary>
	/// Verifies that a <see cref="DeviceTargetV2"/> without tags deserializes with an empty, non-null tag dictionary.
	/// </summary>
	[Fact]
	public void DeviceTargetV2_WithoutTags_RoundTripsWithEmptyTags()
	{
		// Act
		DeviceTargetV2 result = RoundTrip(new DeviceTargetV2("r1", "10.0.0.1"));

		// Assert
		Assert.NotNull(result.Tags);
		Assert.Empty(result.Tags);
		Assert.Null(result.ServiceKey);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceParsedRecordV2"/> round-trips scalar and list values.
	/// </summary>
	[Fact]
	public void DeviceParsedRecordV2_RoundTrips()
	{
		// Arrange
		DeviceParsedRecordV2 record = new(
			new Dictionary<string, string> { ["HOSTNAME"] = "r1" },
			new Dictionary<string, List<string>> { ["SERIAL"] = ["A", "B"] });

		// Act
		DeviceParsedRecordV2 result = RoundTrip(record);

		// Assert
		Assert.Equal("r1", result.Values["HOSTNAME"]);
		Assert.Equal(["A", "B"], result.ListValues["SERIAL"]);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigGuardV2"/> round-trips.
	/// </summary>
	[Fact]
	public void DeviceConfigGuardV2_RoundTrips()
	{
		// Arrange
		DeviceConfigGuardV2 guard = new("show run | include ntp", "ntp server 10.0.0.9", "ntp");

		// Act
		DeviceConfigGuardV2 result = RoundTrip(guard);

		// Assert
		Assert.Equal(guard, result);
	}

	#endregion

	#region Failure data

	/// <summary>
	/// Verifies that the failure category and the retry flag of a command result survive the round trip with non-default values, and that a result without a failure keeps both unset (the members are nullable,
	/// so a successful result does not claim an unknown failure that cannot be retried).
	/// </summary>
	[Fact]
	public void DeviceCommandResultV2_FailureData_RoundTrips()
	{
		// Arrange
		DeviceCommandResultV2 failed = new("show version", ErrorCode: DeviceErrorCodes.TIMEOUT, Error: "no prompt") { FailureKind = DeviceFailureKind.ReadTimeout, IsRetriable = true };
		DeviceCommandResultV2 succeeded = new("show version", "ok");

		// Act
		DeviceCommandResultV2 failedBack = RoundTrip(failed);
		DeviceCommandResultV2 succeededBack = RoundTrip(succeeded);

		// Assert
		Assert.Equal(DeviceFailureKind.ReadTimeout, failedBack.FailureKind);
		Assert.True(failedBack.IsRetriable);
		Assert.Null(succeededBack.FailureKind);
		Assert.Null(succeededBack.IsRetriable);
	}

	/// <summary>
	/// Verifies that the failure data of the probe and the detection results, which report a transport failure instead of raising it, survive the round trip, including the category the activity adds itself.
	/// </summary>
	[Fact]
	public void ProbeAndDetectResults_FailureData_RoundTrips()
	{
		// Arrange
		DeviceProbeResultV2 probe = new(false, "10.0.0.5", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED, Error: "rejected") { FailureKind = DeviceFailureKind.AuthenticationFailed, IsRetriable = false };
		DeviceDetectResultV2 detect = new(false, "10.0.0.5", 22, ErrorCode: DeviceErrorCodes.TIMEOUT, Error: "too slow") { FailureKind = DeviceFailureKind.ActivityTimeout, IsRetriable = true };

		// Act
		DeviceProbeResultV2 probeBack = RoundTrip(probe);
		DeviceDetectResultV2 detectBack = RoundTrip(detect);

		// Assert
		Assert.Equal(DeviceFailureKind.AuthenticationFailed, probeBack.FailureKind);
		Assert.False(probeBack.IsRetriable);
		Assert.Equal(DeviceFailureKind.ActivityTimeout, detectBack.FailureKind);
		Assert.True(detectBack.IsRetriable);
	}

	/// <summary>
	/// Verifies that the three-state rollback outcome of a configuration result survives the round trip with each value, next to the booleans it refines, and that the result keeps them consistent as the
	/// worker fills them.
	/// </summary>
	/// <param name="rollback">The outcome.</param>
	/// <param name="attempted">Whether rollback lines were sent.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false)]
	public void DeviceConfigResultV2_RollbackOutcome_RoundTrips(NetTillerRollbackOutcome rollback, bool attempted)
	{
		// Arrange
		DeviceConfigResultV2 result = new(Applied: false, ErrorDetected: true, ErrorLine: "bogus", RolledBack: rollback == NetTillerRollbackOutcome.RolledBack)
		{
			Rollback = rollback,
			RollbackAttempted = attempted,
			FailureKind = DeviceFailureKind.ConfigRejected,
			IsRetriable = false,
		};

		// Act
		DeviceConfigResultV2 back = RoundTrip(result);

		// Assert
		Assert.Equal(rollback, back.Rollback);
		Assert.Equal(attempted, back.RollbackAttempted);
		Assert.Equal(rollback == NetTillerRollbackOutcome.RolledBack, back.RolledBack);
		Assert.Equal(DeviceFailureKind.ConfigRejected, back.FailureKind);
		Assert.False(back.IsRetriable);
	}

	/// <summary>
	/// Verifies that a configuration result that does not report a rejection leaves the failure data unset, and reads as nothing to undo.
	/// </summary>
	[Fact]
	public void DeviceConfigResultV2_WithoutARejection_HasNoFailureDataAndNothingToUndo()
	{
		// Act
		DeviceConfigResultV2 back = RoundTrip(new DeviceConfigResultV2(Applied: true));

		// Assert
		Assert.Null(back.FailureKind);
		Assert.Null(back.IsRetriable);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, back.Rollback);
	}

	/// <summary>
	/// Verifies that the failure kinds of the results are a stable, documented list: the mirrored library categories keep their values, and the one member of the activity layer is outside that range.
	/// </summary>
	[Fact]
	public void DeviceFailureKind_HasTheDocumentedValues()
	{
		// Act
		(string Name, int Value)[] values = [.. Enum.GetValues<DeviceFailureKind>().Select(static kind => (kind.ToString(), (int)kind))];

		// Assert
		Assert.Equal(
			[
				("Unknown", 0), ("ConnectFailed", 1), ("ConnectTimeout", 2), ("AuthenticationFailed", 3), ("HostKeyRejected", 4), ("ReadFailed", 5), ("ReadTimeout", 6), ("OutputLimitExceeded", 7),
				("PromptNotFound", 8), ("ModeChangeFailed", 9), ("ConfigRejected", 10), ("CommitOutcomeUnknown", 11), ("DeviceBusy", 12), ("Unsupported", 13), ("FileTransferFailed", 14), ("LeaseStoreUnavailable", 15), ("LockoutGuard", 16), ("AuthorizationDenied", 17), ("ProtocolError", 18), ("ActivityTimeout", 100),
			],
			values);
	}

	#endregion
}
