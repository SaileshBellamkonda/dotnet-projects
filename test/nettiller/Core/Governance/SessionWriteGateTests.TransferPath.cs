// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class SessionWriteGateTests
{
	#region The question names the path the device will see

	/// <summary>Gets the uploads that name a file system, with the text the gate is asked for each: the direction and the file system joined to the remote path as the command set of the platform joins them.</summary>
	/// <value>The device type, the file system, the remote path, and the expected text.</value>
	public static TheoryData<string, string, string, string> JoinedUploads =>
		new()
		{
			{ "cisco_ios", "flash:", "image.bin", "Put flash:/image.bin" },
			{ "cisco_ios", "flash:", "flash:/image.bin", "Put flash:/image.bin" },
			{ "cisco_ios", "bootflash:", "images/image.bin", "Put bootflash:/images/image.bin" },
			{ "linux", "/srv", "backup.tgz", "Put /srv/backup.tgz" },
			{ "linux", "/var/tmp", "backup.tgz", "Put /var/tmp/backup.tgz" },
			{ "linux", "/srv/", "sub/backup.tgz", "Put /srv/sub/backup.tgz" },
		};

	/// <summary>
	/// Verifies that the gate is told the joined path when the request names a file system: the direction, one space, and the file system joined to the remote path, so the text is the path of the file on the device and a rule on its
	/// prefix sees it; the local path and the content are not in it.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="fileSystem">The file system the request names.</param>
	/// <param name="remotePath">The remote path of the request.</param>
	/// <param name="expected">The text the gate is expected to be asked.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(JoinedUploads))]
	public async Task TransferFileAsync_UploadWithAFileSystem_TellsTheGateTheJoinedPath(string deviceType, string fileSystem, string remotePath, string expected)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new(deviceType, gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, Content = _transferred };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(WriteKind.FileTransfer, write.Kind);
		Assert.Equal(expected, write.Text);
		Assert.Empty(rig.Sessions.Connections);
	}

	/// <summary>
	/// Verifies that a gate with a rule on a prefix cannot be bypassed by setting a file system on the request: the rule matches only the joined path, so an upload whose remote path alone does not start with the prefix is denied
	/// all the same, and nothing is opened for it.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="prefix">The prefix the rule denies.</param>
	/// <param name="fileSystem">The file system the request names.</param>
	/// <param name="remotePath">The remote path of the request, which does not start with <paramref name="prefix"/>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("cisco_ios", "Put flash:", "flash:", "image.bin")]
	[InlineData("linux", "Put /srv/", "/srv", "backup.tgz")]
	public async Task TransferFileAsync_UploadWithAFileSystem_UnderAPrefixDenyRule_IsDeniedByTheJoinedPathOnly(string deviceType, string prefix, string fileSystem, string remotePath)
	{
		// Arrange
		Assert.False(string.Concat("Put ", remotePath).StartsWith(prefix, StringComparison.Ordinal), "The remote path alone must not match the prefix, or the row does not show that the joined path is what is matched.");
		RecordingGate gate = new((request, _) => ValueTask.FromResult(request.Writes.Any(write => write.Text.StartsWith(prefix, StringComparison.Ordinal)) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow()));
		using TransferRig rig = new(deviceType, gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, Content = _transferred };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		_ = Assert.Single(gate.Requests);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Channel.Uploads);
	}

	/// <summary>
	/// Verifies that a request that names no file system, and whose path names none, keeps the text of the question as the remote path of the request: the direction, one space, and the remote path as the caller gave it.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="remotePath">The remote path of the request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("linux", "backup.tgz")]
	[InlineData("linux", "sub/backup.tgz")]
	[InlineData("cisco_ios", "image.bin")]
	public async Task TransferFileAsync_UploadWithNoFileSystem_KeepsTheRemotePathAsTheCallerGaveIt(string deviceType, string remotePath)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new(deviceType, gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(remotePath), Ct));

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"Put {remotePath}" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>Gets the uploads whose remote path is absolute while the request names a file system, which is the case where a naive concatenation and the join of the platform differ.</summary>
	/// <value>The device type, the file system, the absolute remote path, and the expected text.</value>
	public static TheoryData<string, string, string, string> AbsolutePathUploads =>
		new()
		{
			{ "linux", "/srv", "/etc/x", "Put /etc/x" },
			{ "linux", "/srv/", "/etc/x", "Put /etc/x" },
			{ "cisco_ios", "flash:", "/image.bin", "Put flash:/image.bin" },
		};

	/// <summary>
	/// Verifies that the gate is told the path of the file on the device when the remote path is absolute and the request names a file system: the text is built by the very call that the engine makes for the shell and the file channel
	/// (<see cref="FileTransferPlan.ValidateFullPath"/>, which joins the file system and the path with the command set of the platform), so a rule on the path that the device writes to sees that path. On Linux an absolute path
	/// wins over the file system, so the text is the absolute path alone and not the file system and the path run together.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="fileSystem">The file system the request names.</param>
	/// <param name="remotePath">The absolute remote path of the request.</param>
	/// <param name="expected">The text the gate is expected to be asked.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(AbsolutePathUploads))]
	public async Task TransferFileAsync_UploadWithAFileSystemAndAnAbsolutePath_TellsTheGateTheAbsolutePath(string deviceType, string fileSystem, string remotePath, string expected)
	{
		// Arrange
		Assert.True(AllDrivers.Registry.TryGetFileTransferCommandSet(deviceType, out FileTransferCommandSet? commandSet));
		string devicePath = FileTransferPlan.ValidateFullPath(commandSet, fileSystem, remotePath);
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new(deviceType, gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, Content = _transferred };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal($"Put {devicePath}", write.Text);
		Assert.Equal(expected, write.Text);
	}

	/// <summary>
	/// Verifies the documented limit of the text: it is the joined path as it stands and is not canonicalised, so a path with <c>..</c> segments reaches the gate with the segments in it (<c>Put /srv/../etc/x</c>), and a rule on
	/// a prefix has to allow for them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UploadWithDotDotSegments_TellsTheGateThePathUnnormalised()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new("linux", gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = "../etc/x", FileSystem = "/srv", Content = _transferred };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = "Put /srv/../etc/x" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>
	/// Verifies that an upload to a platform that stages it is one question that carries the joined path, and that the move of the staged file into place is made under it: the gate is asked once with the path of the file on the device,
	/// and the destination of the move is that path.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_StagedUploadWithAFileSystem_IsOneQuestionWithTheJoinedPath_AndTheMoveIsUnderIt()
	{
		// Arrange
		RecordingGate gate = new();
		using TransferRig rig = new("linux", gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = "backup.tgz", FileSystem = "/var/tmp", Content = _transferred };

		// Act
		_ = await rig.Client.TransferFileAsync(Target, request, Ct);

		// Assert
		(string _, string destination) = Assert.Single(rig.Linux.Moves);
		Assert.Equal(LINUX_PATH, destination);
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"Put {LINUX_PATH}" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	#endregion
}
