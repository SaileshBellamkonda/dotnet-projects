// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Round-trips every SSH/SFTP step DTO through <see cref="JsonPayloadSerializer"/> — the same serializer
/// <see cref="MethodStep"/> uses to move step arguments and results across the wire — proving the shapes survive
/// serialization exactly as a scheduled step call would experience them.
/// </summary>
public sealed class SshDtoSerializationTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static T RoundTrip<T>(T value) => (T)_serializer.Deserialize(_serializer.Serialize(value), typeof(T))!;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshConnectionOverrideV1_ExposesExactlyHostAndPort()
	{
		// Arrange
		PropertyInfo[] properties = typeof(SshConnectionOverrideV1).GetProperties(BindingFlags.Public | BindingFlags.Instance);

		// Act
		string[] names = [.. properties.Select(static p => p.Name).OrderBy(static n => n, StringComparer.Ordinal)];

		// Assert — locks the no-username-override decision at the type level.
		Assert.Equal(["Host", "Port"], names);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SftpListRecords_RoundTrip()
	{
		SftpListRequestV1 request = new("in", "*.csv", Recursive: true, MaxEntries: 5, new SshConnectionOverrideV1("jump.test", 2222));
		SftpListResultV1 result = new([new SftpEntryV1("a.csv", "in/a.csv", IsDirectory: false, IsLink: true, 12, DateTimeOffset.UnixEpoch)], Truncated: true);

		SftpListRequestV1 sent = RoundTrip(request);
		SftpListResultV1 read = RoundTrip(result);

		Assert.Equal(
			(request.RemotePath, request.Pattern, request.Recursive, request.MaxEntries, request.Connection),
			(sent.RemotePath, sent.Pattern, sent.Recursive, sent.MaxEntries, sent.Connection));
		Assert.Equal(result.Entries, read.Entries);
		Assert.True(read.Truncated);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SftpExistsRecords_RoundTrip()
	{
		SftpExistsRequestV1 request = new("in/a.csv", new SshConnectionOverrideV1(Port: 2222));
		SftpExistsResultV1 result = new(Exists: true, IsDirectory: true, 0, DateTimeOffset.UnixEpoch);

		SftpExistsRequestV1 sent = RoundTrip(request);
		SftpExistsResultV1 read = RoundTrip(result);

		Assert.Equal((request.RemotePath, request.Connection), (sent.RemotePath, sent.Connection));
		Assert.Equal(
			(result.Exists, result.IsDirectory, result.Size, result.ModifiedAt),
			(read.Exists, read.IsDirectory, read.Size, read.ModifiedAt));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SftpChangeRecords_RoundTrip()
	{
		SshConnectionOverrideV1 connection = new("jump.test", 2222);
		SftpMoveRequestV1 move = RoundTrip(new SftpMoveRequestV1("a", "b", Overwrite: true, connection));
		SftpDeleteRequestV1 delete = RoundTrip(new SftpDeleteRequestV1("a", Recursive: true, IgnoreMissing: false, connection));
		SftpCreateDirectoryRequestV1 create = RoundTrip(new SftpCreateDirectoryRequestV1("a", connection));

		Assert.Equal(("a", "b", true, connection), (move.Source, move.Destination, move.Overwrite, move.Connection));
		Assert.Equal(("a", true, false, connection), (delete.RemotePath, delete.Recursive, delete.IgnoreMissing, delete.Connection));
		Assert.Equal(("a", connection), (create.RemotePath, create.Connection));
		Assert.Equal(("b", true), (RoundTrip(new SftpMoveResultV1("b", AlreadyDone: true)).Destination, RoundTrip(new SftpMoveResultV1("b", AlreadyDone: true)).AlreadyDone));
		Assert.True(RoundTrip(new SftpDeleteResultV1(Deleted: true)).Deleted);
		Assert.True(RoundTrip(new SftpCreateDirectoryResultV1(Created: true)).Created);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshCommandRequestV1_RoundTrips()
	{
		// Arrange
		SshCommandRequestV1 original = new("systemctl restart nginx", new SshConnectionOverrideV1("jump.test", 2222))
		{
			Options = SshRequestOptions.SkipOutput | SshRequestOptions.OnErrorReturnOutput,
			CommandTimeout = TimeSpan.FromMinutes(2),
		};

		// Act
		SshCommandRequestV1 result = RoundTrip(original);

		// Assert
		Assert.Equal(original.Command, result.Command);
		Assert.Equal(original.Connection, result.Connection);
		Assert.Equal(original.Options, result.Options);
		Assert.Equal(original.CommandTimeout, result.CommandTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshCommandResultV1_WithZeroExitStatus_RoundTrips()
	{
		// Arrange
		SshCommandResultV1 original = new("echo ok", 0, "ok\n", Error: null, Duration: TimeSpan.FromMilliseconds(150));

		// Act
		SshCommandResultV1 result = RoundTrip(original);

		// Assert
		Assert.Equal(0, result.ExitStatus);
		Assert.True(result.IsSuccessExitStatus());
		Assert.Equal(original.Output, result.Output);
		Assert.Equal(original.Duration, result.Duration);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshCommandResultV1_WithNullExitStatusAndExitSignal_RoundTrips()
	{
		// Arrange
		SshCommandResultV1 original = new("long-running", ExitStatus: null, ExitSignal: "TERM");

		// Act
		SshCommandResultV1 result = RoundTrip(original);

		// Assert
		Assert.Null(result.ExitStatus);
		Assert.False(result.IsSuccessExitStatus());
		Assert.Equal("TERM", result.ExitSignal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshScriptRequestV1_RoundTrips()
	{
		// Arrange
		SshScriptRequestV1 original = new(["systemctl is-active nginx", "systemctl is-active postgresql"])
		{
			ContinueOnError = true,
			CommandTimeout = TimeSpan.FromSeconds(30),
		};

		// Act
		SshScriptRequestV1 result = RoundTrip(original);

		// Assert
		Assert.Equal(original.Commands, result.Commands);
		Assert.True(result.ContinueOnError);
		Assert.Equal(original.CommandTimeout, result.CommandTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshScriptResultV1_AllSucceeded_IsFalseWhenOneResultFailed()
	{
		// Arrange
		SshScriptResultV1 original = new(
			[new SshCommandResultV1("a", 0), new SshCommandResultV1("b", 1)],
			LastExitStatus: 1,
			Completed: true);

		// Act
		SshScriptResultV1 result = RoundTrip(original);

		// Assert
		Assert.Equal(2, result.Results.Count);
		Assert.False(result.AllSucceeded());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshConnectivityRequestV1_RoundTrips()
	{
		// Arrange
		SshConnectivityRequestV1 original = new(new SshConnectionOverrideV1("probe.test", 22));

		// Act
		SshConnectivityRequestV1 result = RoundTrip(original);

		// Assert
		Assert.Equal(original.Connection, result.Connection);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshConnectivityResultV1_RoundTrips()
	{
		// Arrange
		SshConnectivityResultV1 original = new(
			Connected: true,
			Host: "probe.test",
			Port: 22,
			ServerVersion: "SSH-2.0-OpenSSH_9.6",
			HostKeyName: "ssh-ed25519",
			HostKeyFingerprintSha256: "abc123",
			Duration: TimeSpan.FromMilliseconds(50));

		// Act
		SshConnectivityResultV1 result = RoundTrip(original);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(original.ServerVersion, result.ServerVersion);
		Assert.Equal(original.HostKeyFingerprintSha256, result.HostKeyFingerprintSha256);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SftpUploadRequestV1_RoundTrips()
	{
		// Arrange
		SftpUploadRequestV1 original = new("/opt/app/config.json", LocalPath: @"C:\deploy\config.json")
		{
			CreateRemoteDirectory = true,
			ComputeSha256 = true,
		};

		// Act
		SftpUploadRequestV1 result = RoundTrip(original);

		// Assert
		Assert.Equal(original.RemotePath, result.RemotePath);
		Assert.Equal(original.LocalPath, result.LocalPath);
		Assert.True(result.CreateRemoteDirectory);
		Assert.True(result.ComputeSha256);
		Assert.True(result.Overwrite);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SftpDownloadRequestV1_WithOverwriteFalse_RoundTrips()
	{
		// Arrange — the one DTO in the family whose init bool defaults to true, so a silent binding failure would
		// flip a caller's explicit "don't overwrite" into "overwrite" with nothing catching it.
		SftpDownloadRequestV1 original = new("/opt/app/config.json", LocalPath: @"C:\deploy\config.json")
		{
			Overwrite = false,
		};

		// Act
		SftpDownloadRequestV1 result = RoundTrip(original);

		// Assert
		Assert.False(result.Overwrite);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SftpTransferResultV1_RoundTrips()
	{
		// Arrange
		SftpTransferResultV1 original = new(
			"/opt/app/config.json",
			@"C:\deploy\config.json",
			ByteCount: 1024,
			Sha256: "DEADBEEF",
			Duration: TimeSpan.FromSeconds(1));

		// Act
		SftpTransferResultV1 result = RoundTrip(original);

		// Assert
		Assert.Equal(original.ByteCount, result.ByteCount);
		Assert.Equal(original.Sha256, result.Sha256);
		Assert.Null(result.ContentBase64);
	}
}
