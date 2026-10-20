// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Unit tests verifying that every SSH activity DTO survives a round trip through
/// <see cref="TypelessJsonDataConverter"/>, the converter <c>InternalMethodTaskActivity</c> uses to serialize
/// activity inputs and results into the DTFx orchestration history.
/// </summary>
/// <remarks>
/// This is the highest-value hermetic coverage for this activity family: a DTO shape that fails to round-trip
/// through the typeless converter — an <see langword="object"/>-, interface-, or abstract-typed member, for
/// example — only surfaces at runtime, mid-replay, in a live orchestration.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshDtoSerializationTests
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static T RoundTrip<T>(T value) => _converter.Deserialize<T>(_converter.Serialize(value!));

	/// <summary>
	/// Verifies that <see cref="SshConnectionOverrideV1"/> exposes only <c>Host</c> and <c>Port</c>, so a request can
	/// never carry a username or credential override, which is enforced at the type level.
	/// </summary>
	[Fact]
	public void SshConnectionOverrideV1_ExposesOnlyHostAndPort()
	{
		// Act
		string[] propertyNames = [.. typeof(SshConnectionOverrideV1).GetProperties().Select(static p => p.Name)];

		// Assert
		Assert.Equal(["Host", "Port"], propertyNames);
	}

	/// <summary>
	/// Verifies that <see cref="SshCommandRequestV1"/> round-trips, including a nested connection override and the <c>[Flags]</c> options enum.
	/// </summary>
	[Fact]
	public void SshCommandRequestV1_RoundTrips()
	{
		// Arrange
		SshCommandRequestV1 request = new("systemctl restart nginx", new SshConnectionOverrideV1("10.0.0.5", 2222))
		{
			Options = SshRequestOptions.SkipOutput | SshRequestOptions.OnErrorReturnOutput,
			CommandTimeout = TimeSpan.FromMinutes(2),
		};

		// Act
		SshCommandRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Command, result.Command);
		Assert.Equal(request.Connection?.Host, result.Connection?.Host);
		Assert.Equal(request.Connection?.Port, result.Connection?.Port);
		Assert.Equal(request.Options, result.Options);
		Assert.Equal(request.CommandTimeout, result.CommandTimeout);
	}

	/// <summary>
	/// Verifies that <see cref="SshCommandResultV1"/> round-trips with a zero exit status.
	/// </summary>
	[Fact]
	public void SshCommandResultV1_WithZeroExitStatus_RoundTrips()
	{
		// Arrange
		SshCommandResultV1 result = new("echo hi", 0, "hi\n", null, null, false, false, TimeSpan.FromMilliseconds(150));

		// Act
		SshCommandResultV1 roundTripped = RoundTrip(result);

		// Assert
		Assert.Equal(0, roundTripped.ExitStatus);
		Assert.True(roundTripped.IsSuccessExitStatus());
		Assert.Equal(result.Output, roundTripped.Output);
		Assert.Equal(result.Duration, roundTripped.Duration);
	}

	/// <summary>
	/// Verifies that <see cref="SshCommandResultV1"/> round-trips with a <see langword="null"/> exit status — the
	/// case that signals the channel closed via a signal rather than an exit code, and must never be conflated with
	/// success by a plain deserialization default.
	/// </summary>
	[Fact]
	public void SshCommandResultV1_WithNullExitStatus_RoundTrips()
	{
		// Arrange
		SshCommandResultV1 result = new("long-running", null, ExitSignal: "KILL");

		// Act
		SshCommandResultV1 roundTripped = RoundTrip(result);

		// Assert
		Assert.Null(roundTripped.ExitStatus);
		Assert.False(roundTripped.IsSuccessExitStatus());
		Assert.Equal("KILL", roundTripped.ExitSignal);
	}

	/// <summary>
	/// Verifies that <see cref="SshScriptRequestV1"/> round-trips its command list.
	/// </summary>
	[Fact]
	public void SshScriptRequestV1_RoundTrips()
	{
		// Arrange
		SshScriptRequestV1 request = new(["systemctl is-active nginx", "systemctl is-active postgresql"])
		{
			ContinueOnError = true,
		};

		// Act
		SshScriptRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Commands, result.Commands);
		Assert.True(result.ContinueOnError);
	}

	/// <summary>
	/// Verifies that <see cref="SshScriptResultV1"/> round-trips its nested list of <see cref="SshCommandResultV1"/> results.
	/// </summary>
	[Fact]
	public void SshScriptResultV1_RoundTrips()
	{
		// Arrange
		SshScriptResultV1 result = new(
			[
				new SshCommandResultV1("cmd1", 0),
				new SshCommandResultV1("cmd2", 1),
			],
			LastExitStatus: 1,
			Completed: true,
			Duration: TimeSpan.FromSeconds(3));

		// Act
		SshScriptResultV1 roundTripped = RoundTrip(result);

		// Assert
		Assert.Equal(2, roundTripped.Results.Count);
		Assert.Equal("cmd1", roundTripped.Results[0].Command);
		Assert.Equal(0, roundTripped.Results[0].ExitStatus);
		Assert.Equal("cmd2", roundTripped.Results[1].Command);
		Assert.False(roundTripped.AllSucceeded());
	}

	/// <summary>
	/// Verifies that <see cref="SshConnectivityRequestV1"/> round-trips its connection override.
	/// </summary>
	[Fact]
	public void SshConnectivityRequestV1_RoundTrips()
	{
		// Arrange
		SshConnectivityRequestV1 request = new(new SshConnectionOverrideV1("10.0.0.5", 2222));

		// Act
		SshConnectivityRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.Connection?.Host, result.Connection?.Host);
		Assert.Equal(request.Connection?.Port, result.Connection?.Port);
	}

	/// <summary>
	/// Verifies that <see cref="SshConnectivityResultV1"/> round-trips.
	/// </summary>
	[Fact]
	public void SshConnectivityResultV1_RoundTrips()
	{
		// Arrange
		SshConnectivityResultV1 result = new(
			Connected: true,
			Host: "ssh.example.com",
			Port: 22,
			ServerVersion: "SSH-2.0-OpenSSH_9.6",
			HostKeyName: "ssh-ed25519",
			HostKeyFingerprintSha256: "abc123",
			Duration: TimeSpan.FromMilliseconds(80));

		// Act
		SshConnectivityResultV1 roundTripped = RoundTrip(result);

		// Assert
		Assert.True(roundTripped.Connected);
		Assert.Equal(result.HostKeyFingerprintSha256, roundTripped.HostKeyFingerprintSha256);
		Assert.Null(roundTripped.Error);
	}

	/// <summary>
	/// Verifies that <see cref="SftpUploadRequestV1"/> round-trips with a local path and both boolean flags set.
	/// </summary>
	[Fact]
	public void SftpUploadRequestV1_RoundTrips()
	{
		// Arrange
		SftpUploadRequestV1 request = new("/opt/app/config.json", LocalPath: @"C:\deploy\config.json")
		{
			CreateRemoteDirectory = true,
			ComputeSha256 = true,
		};

		// Act
		SftpUploadRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.RemotePath, result.RemotePath);
		Assert.Equal(request.LocalPath, result.LocalPath);
		Assert.Null(result.InlineContentBase64);
		Assert.True(result.CreateRemoteDirectory);
		Assert.True(result.ComputeSha256);
	}

	/// <summary>
	/// Verifies that <see cref="SftpDownloadRequestV1"/> round-trips with <c>Overwrite</c> explicitly set to
	/// <see langword="false"/> — the non-default value for that <c>init</c> property. Newtonsoft sets <c>init</c>
	/// properties after the positional constructor runs, so a deserialization that silently keeps the constructor's
	/// implicit default would flip a caller's explicit "do not overwrite" into "overwrite" without ever throwing.
	/// </summary>
	[Fact]
	public void SftpDownloadRequestV1_WithOverwriteFalse_RoundTrips()
	{
		// Arrange
		SftpDownloadRequestV1 request = new("/opt/app/config.json", LocalPath: @"C:\deploy\config.json")
		{
			Overwrite = false,
			ComputeSha256 = true,
		};

		// Act
		SftpDownloadRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal(request.RemotePath, result.RemotePath);
		Assert.Equal(request.LocalPath, result.LocalPath);
		Assert.False(result.Overwrite);
		Assert.True(result.ComputeSha256);
		Assert.False(result.ReturnInlineContent);
	}

	/// <summary>
	/// Verifies that <see cref="SftpTransferResultV1"/> round-trips.
	/// </summary>
	[Fact]
	public void SftpTransferResultV1_RoundTrips()
	{
		// Arrange
		SftpTransferResultV1 result = new(
			RemotePath: "/opt/app/config.json",
			LocalPath: @"C:\deploy\config.json",
			ByteCount: 4096,
			Sha256: "DEADBEEF",
			Duration: TimeSpan.FromSeconds(1));

		// Act
		SftpTransferResultV1 roundTripped = RoundTrip(result);

		// Assert
		Assert.Equal(result.ByteCount, roundTripped.ByteCount);
		Assert.Equal(result.Sha256, roundTripped.Sha256);
		Assert.Null(roundTripped.ContentBase64);
	}
}
