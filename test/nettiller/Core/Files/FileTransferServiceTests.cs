// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// End-to-end tests of <see cref="FileTransferService"/> over scripted device transcripts and a scripted file transfer provider.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property tests reproducible; nothing here is security related.")]
public sealed partial class FileTransferServiceTests
{
	private const string WRONG_MD5 = "00000000000000000000000000000000";

	private static readonly byte[] _image = Encoding.ASCII.GetBytes("IOS image bytes");

	private static readonly byte[] _other = Encoding.ASCII.GetBytes("a different image");

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static string Sha256Of(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

	private static FileTransferRequest Put(string remotePath, byte[]? content = null, string? localPath = null, bool overwrite = false, bool verify = true, string? fileSystem = null) =>
		new()
		{
			Direction = FileTransferDirection.Put,
			RemotePath = remotePath,
			Content = content is null ? null : (ReadOnlyMemory<byte>?)content,
			LocalPath = localPath,
			Overwrite = overwrite,
			VerifyHash = verify,
			FileSystem = fileSystem,
		};

	private static FileTransferRequest Get(string remotePath, string localPath, bool overwrite = false, bool verify = true) =>
		new()
		{
			Direction = FileTransferDirection.Get,
			RemotePath = remotePath,
			LocalPath = localPath,
			Overwrite = overwrite,
			VerifyHash = verify,
		};

	private static void ConnectIosDeviceToProvider(IosFileDevice device, ScriptedFileTransferProvider provider) =>
		provider.OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content;

	private static void PlaceOnIosDevice(IosFileDevice device, ScriptedFileTransferProvider provider, string name, byte[] content)
	{
		device.Files[name] = content;
		provider.Remote[$"flash:/{name}"] = content;
	}

	private async Task<DeviceSession> OpenIosAsync(IosFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("cisco_ios", transport, _time);
	}

	private async Task<DeviceSession> OpenLinuxAsync(LinuxFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("linux", transport, _time);
	}

	#region Linux

	/// <summary>
	/// Verifies a Linux upload: a relative path lands in the default directory, the file is staged next to it, verified there with its SHA-256, moved into place,
	/// and the copy goes to the staged path with an owner-only mode.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPut_UploadsAndVerifiesTheSha256()
	{
		// Arrange
		byte[] archive = Encoding.ASCII.GetBytes("archive bytes");
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);
		FileTransferEnvironment environment = new() { NewStagingToken = static () => "t0k" };

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("backup.tgz", archive), null, environment, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(Sha256Of(archive), result.Sha256);
		Assert.Equal("/var/tmp/.nettiller-t0k.part/upload", Assert.Single(provider.Uploads).RemotePath);
		Assert.Equal(
			[
				"""sh -c 'if test -e "$1" || test -h "$1"; then echo NETTILLER_""EXISTS; else echo NETTILLER_""ABSENT; fi' nettiller '/var/tmp/backup.tgz'""",
				"df -Pk -- '/var/tmp'",
				"""sh -c 'umask 077 && mkdir -m 700 -- "$1" && echo NETTILLER_""STAGED' nettiller '/var/tmp/.nettiller-t0k.part'""",
				"sha256sum < '/var/tmp/.nettiller-t0k.part/upload'",
				"""sh -c 'm=$(stat -L -c %a -- "$2" 2>/dev/null); r=COPIED; case $m in ""|*[!0-7]*) m=600; r=RESTRICTED; test -e "$2" || { m=; r=DEFAULT; };; *) m=$(printf %o $((0$m&0777)));; esac; test -z "$m" || chmod -- "$m" "$1" 2>/dev/null || r=FAILED; echo NETTILLER_""MODE_$r' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/backup.tgz'""",
				"""sh -c 'test ! -d "$2" && mv -f -- "$1" "$2" && { rmdir -- "$3" 2>/dev/null; echo NETTILLER_""MOVED; }' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/backup.tgz' '/var/tmp/.nettiller-t0k.part'""",
			],
			device.Commands);
		Assert.Equal([("/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz")], device.Moves);
		Assert.Equal(["/var/tmp/backup.tgz"], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal((FileTransferDirection.Put, "/var/tmp/.nettiller-t0k.part/upload", (UnixFileMode?)(UnixFileMode.UserRead | UnixFileMode.UserWrite)), Assert.Single(provider.Calls));
	}

	/// <summary>
	/// Verifies a Linux download of an absolute path.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxGet_DownloadsAndVerifies()
	{
		// Arrange
		byte[] archive = Encoding.ASCII.GetBytes("archive bytes");
		using TempDirectory root = new();
		LinuxFileDevice device = new();
		device.Files["/srv/backup.tgz"] = archive;
		ScriptedFileTransferProvider provider = new();
		provider.Remote["/srv/backup.tgz"] = archive;
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Get("/srv/backup.tgz", "backup.tgz"), root.Path, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(archive, await File.ReadAllBytesAsync(root.Combine("backup.tgz"), Ct));
	}

	/// <summary>
	/// Verifies that a Linux path with shell metacharacters reaches the device only quoted, and the file is still transferred.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWithShellMetacharacters_QuotesEveryCommand()
	{
		// Arrange
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("/var/tmp/it's $(reboot);x", _image), null, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.All(device.Commands, static command => Assert.DoesNotContain("$(reboot)", command.Replace("'/var/tmp/it'\\''s $(reboot);x'", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal));
	}

	#endregion

	#region Request validation and failures

	/// <summary>
	/// Verifies the request shape rules: an upload needs exactly one source, a download needs a local path and no inline content.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WithAnInvalidRequestShape_ThrowsArgumentException()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferRequest[] invalid =
		[
			Put("flash:/image.bin"),
			Put("flash:/image.bin", _image, "image.bin"),
			Get("flash:/image.bin", "image.bin") with { Content = _image },
			Get("flash:/image.bin", "image.bin") with { LocalPath = null },
			Put("flash:/image.bin", _image) with { Direction = (FileTransferDirection)99 },
		];

		// Act & Assert
		foreach (FileTransferRequest request in invalid)
		{
			await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(session, provider, request, null, Ct));
		}

		Assert.Empty(provider.Calls);
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies that an IOS request whose remote path ends in a line break is refused before anything reaches the device, for both directions.
	/// This is the public route to the path validator of the platform (the service validates the request before it sends a command): a path that slips
	/// through it (<c>$</c> matches before a final <c>\n</c>) is interpolated into a <c>dir</c>, <c>verify</c> or <c>delete</c> command.
	/// A file system name cannot reach the device this way (it is joined to the path, which puts the line break in the middle of
	/// the full path); its own check is covered on the platform.
	/// </summary>
	[Theory]
	[InlineData(FileTransferDirection.Put, "flash:/image.bin\n", null)]
	[InlineData(FileTransferDirection.Put, "image.bin\n", "flash:")]
	[InlineData(FileTransferDirection.Get, "flash:/image.bin\n", null)]
	[InlineData(FileTransferDirection.Get, "image.bin\n", "flash:")]
	public async Task TransferAsync_IosPathWithATrailingLineBreak_IsRefusedBeforeAnythingIsSent(FileTransferDirection direction, string remotePath, string? fileSystem)
	{
		// Arrange
		// A real root: without one a download is refused for that reason before it reaches the device, which would hide the check under test.
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		FileTransferRequest request = direction == FileTransferDirection.Put
			? Put(remotePath, _image, fileSystem: fileSystem)
			: Get(remotePath, "image.bin") with { FileSystem = fileSystem };
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, request, root.Path, Ct));

		// Assert
		Assert.Empty(device.Commands);
		Assert.Empty(provider.Calls);
		Assert.DoesNotContain("image.bin", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies null argument handling of the service and the shape rules of the plan.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WithNullArguments_Throws()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferPlan plan = PlanFor(Put("flash:/image.bin", _image), "cisco_ios", null);

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(null!, provider, plan, FileTransferEnvironment.Default, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(session, null!, plan, FileTransferEnvironment.Default, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(session, provider, null!, FileTransferEnvironment.Default, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(session, provider, plan, null!, Ct));
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies that remote paths that could inject CLI text are refused before any command is sent.
	/// </summary>
	[Theory]
	[InlineData("flash:/image.bin\nreload")]
	[InlineData("flash:/image.bin | include x")]
	[InlineData("flash:/imag e.bin")]
	public async Task TransferAsync_WithAnUnsafeRemotePath_IsRefusedBeforeAnyCommand(string remotePath)
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, Put(remotePath, _image), null, Ct));
		Assert.Empty(device.Commands);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a failure of the file channel reaches the caller unchanged and no verification runs.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WhenTheFileChannelFails_PropagatesTheFailure()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new() { Failure = new DeviceConnectionException("The file channel failed.") };
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceConnectionException exception = await Assert.ThrowsAsync<DeviceConnectionException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, Ct));

		// Assert
		Assert.Equal("The file channel failed.", exception.Message);
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("verify", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that cancelling during the copy surfaces as an <see cref="OperationCanceledException"/>.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WhenCancelledDuringTheCopy_ThrowsOperationCanceled()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		provider.BeforeTransfer = async token =>
		{
			await cancellation.CancelAsync();
			token.ThrowIfCancellationRequested();
		};
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, cancellation.Token));
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("verify", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a token that is already cancelled stops the transfer before it starts.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WithACancelledToken_ThrowsOperationCanceled()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, cancellation.Token));
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that exceeding the transfer time limit is a <see cref="DeviceFileTransferException"/> (not a cancellation) and closes the client.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WhenTheTimeLimitIsExceeded_ThrowsFileTransferException()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ManualTimeProvider clock = new();
		provider.BeforeTransfer = token =>
		{
			clock.Advance(TimeSpan.FromMinutes(11));
			return Task.Delay(Timeout.Infinite, token);
		};
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferEnvironment environment = new() { Time = clock, TransferTimeout = TimeSpan.FromMinutes(10) };

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, environment, Ct));

		// Assert
		Assert.Contains("time limit", exception.Message, StringComparison.Ordinal);
	}

	#endregion

	private sealed class UploadComparer : IEqualityComparer<(string RemotePath, byte[] Content)>
	{
		public bool Equals((string RemotePath, byte[] Content) x, (string RemotePath, byte[] Content) y) =>
			string.Equals(x.RemotePath, y.RemotePath, StringComparison.Ordinal) && x.Content.AsSpan().SequenceEqual(y.Content);

		public int GetHashCode((string RemotePath, byte[] Content) obj) => obj.RemotePath.GetHashCode(StringComparison.Ordinal);
	}
}
