// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

public sealed partial class DeviceDtoSerializationTests
{
	#region Requests

	/// <summary>
	/// Verifies that a command input persisted without the read intent, as the engine wrote it before the field existed, loads as one that may change the device, and that a declared read is kept.
	/// </summary>
	[Fact]
	public void CommandRequests_PersistedWithoutTheIntent_LoadAsMayChange()
	{
		// Act
		DeviceCommandRequestV2 command = (DeviceCommandRequestV2)_serializer.Deserialize("""{"command":"show version"}""", typeof(DeviceCommandRequestV2))!;
		DeviceCommandBatchRequestV2 batch = (DeviceCommandBatchRequestV2)_serializer.Deserialize("""{"commands":["show clock"],"stopOnError":false}""", typeof(DeviceCommandBatchRequestV2))!;
		DeviceCommandRequestV2 declared = RoundTrip(new DeviceCommandRequestV2("show version") { Intent = DeviceCommandIntent.ReadOnly });
		DeviceCommandBatchRequestV2 declaredBatch = RoundTrip(new DeviceCommandBatchRequestV2(["show clock"]) { Intent = DeviceCommandIntent.ReadOnly });

		// Assert
		Assert.Equal("show version", command.Command);
		Assert.Equal(DeviceCommandIntent.MayChange, command.Intent);
		Assert.Equal(["show clock"], batch.Commands);
		Assert.False(batch.StopOnError);
		Assert.Equal(DeviceCommandIntent.MayChange, batch.Intent);
		Assert.Equal(DeviceCommandIntent.ReadOnly, declared.Intent);
		Assert.Equal(DeviceCommandIntent.ReadOnly, declaredBatch.Intent);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandRequestV2"/> round-trips, including the nested override and the flags enum.
	/// </summary>
	[Fact]
	public void DeviceCommandRequestV2_RoundTrips()
	{
		// Arrange
		DeviceCommandRequestV2 request = new("show version", new DeviceConnectionOverrideV2("10.0.0.5", 2222, "cisco_ios"))
		{
			Options = DeviceCommandOptions.ParseOutput | DeviceCommandOptions.ReturnParsedOnly | DeviceCommandOptions.OnErrorReturnOutput,
			ReadTimeout = TimeSpan.FromSeconds(45),
			ExpectPattern = "#$",
			ErrorPattern = "% Invalid",
			TemplateName = "cisco_ios_show_version",
		};

		// Act
		DeviceCommandRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Command, result.Command);
		Assert.Equal(request.Connection, result.Connection);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.ReadTimeout, result.ReadTimeout);
		Assert.Equal(request.ExpectPattern, result.ExpectPattern);
		Assert.Equal(request.ErrorPattern, result.ErrorPattern);
		Assert.Equal(request.TemplateName, result.TemplateName);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceCommandBatchRequestV2"/> round-trips with <c>StopOnError</c> set to its
	/// non-default value: the serializer must apply it after construction, so a deserialization that kept the
	/// initializer's default would silently flip an explicit "do not stop" into "stop".
	/// </summary>
	[Fact]
	public void DeviceCommandBatchRequestV2_WithStopOnErrorFalse_RoundTrips()
	{
		// Arrange
		DeviceCommandBatchRequestV2 request = new(["show clock", "show ntp status"])
		{
			Options = DeviceCommandOptions.SkipOutput,
			ReadTimeout = TimeSpan.FromSeconds(10),
			ErrorPattern = "^%",
			StopOnError = false,
		};

		// Act
		DeviceCommandBatchRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Commands, result.Commands);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.ReadTimeout, result.ReadTimeout);
		Assert.Equal(request.ErrorPattern, result.ErrorPattern);
		Assert.False(result.StopOnError);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceProbeRequestV2"/> round-trips its override.
	/// </summary>
	[Fact]
	public void DeviceProbeRequestV2_RoundTrips()
	{
		// Arrange
		DeviceProbeRequestV2 request = new(new DeviceConnectionOverrideV2(Port: 830));

		// Act
		DeviceProbeRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Connection, result.Connection);
		Assert.Null(RoundTrip(new DeviceProbeRequestV2()).Connection);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceDetectRequestV2"/> round-trips its override.
	/// </summary>
	[Fact]
	public void DeviceDetectRequestV2_RoundTrips()
	{
		// Arrange
		DeviceDetectRequestV2 request = new(new DeviceConnectionOverrideV2(Port: 830));

		// Act
		DeviceDetectRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Connection, result.Connection);
		Assert.Null(RoundTrip(new DeviceDetectRequestV2()).Connection);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceConfigRequestV2"/> round-trips every member, including the guard and rollback lines.
	/// </summary>
	[Fact]
	public void DeviceConfigRequestV2_RoundTrips()
	{
		// Arrange
		DeviceConfigRequestV2 request = new(["interface Gi0/1", "description uplink"], new DeviceConnectionOverrideV2("sw1.example.net"))
		{
			Options = DeviceConfigOptions.SaveAfter | DeviceConfigOptions.CommitAfter | DeviceConfigOptions.OnErrorRaiseException | DeviceConfigOptions.StayInConfigMode | DeviceConfigOptions.DiscardCandidateOnError,
			Guard = new DeviceConfigGuardV2("show run interface Gi0/1", SkipIfMatches: "description uplink", RequireMatches: "interface Gi0/1"),
			ErrorPattern = "^% ",
			ReadTimeout = TimeSpan.FromSeconds(30),
			CommitComment = "change 4711",
			RollbackCommands = ["interface Gi0/1", "no description"],
			ConfirmedCommitMinutes = 5,
			RequireSaveSupport = true,
		};

		// Act
		DeviceConfigRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Commands, result.Commands);
		Assert.Equal(request.Connection, result.Connection);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.Guard, result.Guard);
		Assert.Equal(request.ErrorPattern, result.ErrorPattern);
		Assert.Equal(request.ReadTimeout, result.ReadTimeout);
		Assert.Equal(request.CommitComment, result.CommitComment);
		Assert.Equal(request.RollbackCommands, result.RollbackCommands);
		Assert.Equal(request.ConfirmedCommitMinutes, result.ConfirmedCommitMinutes);
		Assert.True(result.RequireSaveSupport);
	}

	/// <summary>
	/// Verifies that a configuration request persisted without the requirement of a save loads without it, so an input or a history written before the member runs as it did.
	/// </summary>
	[Fact]
	public void DeviceConfigRequestV2_PersistedWithoutTheSaveRequirement_LoadsWithoutIt()
	{
		// Act
		DeviceConfigRequestV2 persisted = (DeviceConfigRequestV2)_serializer.Deserialize("""{"commands":["a"],"options":32}""", typeof(DeviceConfigRequestV2))!;

		// Assert
		Assert.Equal(DeviceConfigOptions.CommitAfter, persisted.Options);
		Assert.False(persisted.RequireSaveSupport);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceGetConfigRequestV2"/> round-trips the non-default (startup) source.
	/// </summary>
	[Fact]
	public void DeviceGetConfigRequestV2_WithStartupSource_RoundTrips()
	{
		// Arrange
		DeviceGetConfigRequestV2 request = new(new DeviceConnectionOverrideV2("r1")) { Source = DeviceConfigSource.Startup };

		// Act
		DeviceGetConfigRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(DeviceConfigSource.Startup, result.Source);
		Assert.Equal(request.Connection, result.Connection);
	}

	/// <summary>
	/// Verifies that the save and commit requests round-trip.
	/// </summary>
	[Fact]
	public void DeviceConfigSaveAndCommitRequestsV2_RoundTrip()
	{
		// Arrange
		DeviceConfigSaveRequestV2 save = new(new DeviceConnectionOverrideV2("r1", 22));
		DeviceConfigCommitRequestV2 commit = new(new DeviceConnectionOverrideV2("r2")) { Comment = "nightly", ConfirmedCommitMinutes = 10 };

		// Act
		DeviceConfigSaveRequestV2 savedRoundTrip = RoundTrip(save);
		DeviceConfigCommitRequestV2 commitRoundTrip = RoundTrip(commit);

		// Assert
		Assert.Equal(save.Connection, savedRoundTrip.Connection);
		Assert.Equal(commit.Connection, commitRoundTrip.Connection);
		Assert.Equal("nightly", commitRoundTrip.Comment);
		Assert.Equal(10, commitRoundTrip.ConfirmedCommitMinutes);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceFileUploadRequestV2"/> round-trips with <c>VerifyHash</c> set to its non-default value.
	/// </summary>
	[Fact]
	public void DeviceFileUploadRequestV2_WithVerifyHashFalse_RoundTrips()
	{
		// Arrange
		DeviceFileUploadRequestV2 request = new("flash:/image.bin", new DeviceConnectionOverrideV2("r1"))
		{
			LocalPath = "images/image.bin",
			FileSystem = "flash:",
			Overwrite = true,
			VerifyHash = false,
		};

		// Act
		DeviceFileUploadRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.RemotePath, result.RemotePath);
		Assert.Equal(request.LocalPath, result.LocalPath);
		Assert.Null(result.InlineContentBase64);
		Assert.Equal(request.FileSystem, result.FileSystem);
		Assert.True(result.Overwrite);
		Assert.False(result.VerifyHash);
		Assert.Equal(request.Connection, result.Connection);
	}

	/// <summary>
	/// Verifies that an inline <see cref="DeviceFileUploadRequestV2"/> round-trips, and that the defaults survive.
	/// </summary>
	[Fact]
	public void DeviceFileUploadRequestV2_Inline_RoundTripsWithDefaults()
	{
		// Arrange
		DeviceFileUploadRequestV2 request = new("flash:/motd.txt") { InlineContentBase64 = Convert.ToBase64String("hello"u8.ToArray()) };

		// Act
		DeviceFileUploadRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.InlineContentBase64, result.InlineContentBase64);
		Assert.Null(result.LocalPath);
		Assert.False(result.Overwrite);
		Assert.True(result.VerifyHash);
	}

	/// <summary>
	/// Verifies that <see cref="DeviceFileDownloadRequestV2"/> round-trips with <c>VerifyHash</c> set to its non-default value.
	/// </summary>
	[Fact]
	public void DeviceFileDownloadRequestV2_WithVerifyHashFalse_RoundTrips()
	{
		// Arrange
		DeviceFileDownloadRequestV2 request = new("flash:/crash.log", "logs/crash.log", new DeviceConnectionOverrideV2("r1"))
		{
			FileSystem = "flash:",
			Overwrite = true,
			VerifyHash = false,
		};

		// Act
		DeviceFileDownloadRequestV2 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.RemotePath, result.RemotePath);
		Assert.Equal(request.LocalPath, result.LocalPath);
		Assert.Equal(request.FileSystem, result.FileSystem);
		Assert.True(result.Overwrite);
		Assert.False(result.VerifyHash);
		Assert.Equal(request.Connection, result.Connection);
	}

	#endregion
}
