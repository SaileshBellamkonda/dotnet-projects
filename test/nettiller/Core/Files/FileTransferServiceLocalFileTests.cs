// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of what a transfer does when the local side misbehaves (a file that cannot be read, a directory that cannot be written, a file that changes or appears while the transfer runs), and of the
/// branches of the upload that a platform that stages differs in. They run on a command set that belongs to no vendor, so they hold for every platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "The tests that reach the Unix-only calls skip themselves on Windows first.")]
public sealed class FileTransferServiceLocalFileTests
{
	private const string REMOTE = "disk>image.bin";

	// Linux opens this file and fails the first read of it: nothing is mapped at address zero.
	private const string UNREADABLE_ROOT = "/proc/self";

	private const string UNREADABLE_FILE = "mem";

	private const UnixFileMode OWNER_ALL = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

	private static readonly byte[] _image = Encoding.ASCII.GetBytes("device file content");

	private static readonly byte[] _older = Encoding.ASCII.GetBytes("older file content!");

	private static readonly byte[] _changed = Encoding.ASCII.GetBytes("DEVICE FILE CONTENT");

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static FileTransferRequest Get(string localPath, bool overwrite = false) =>
		new() { Direction = FileTransferDirection.Get, RemotePath = "image.bin", LocalPath = localPath, Overwrite = overwrite, VerifyHash = true };

	private static FileTransferRequest PutFile(string localPath, bool overwrite = false) =>
		new() { Direction = FileTransferDirection.Put, RemotePath = "image.bin", LocalPath = localPath, Overwrite = overwrite, VerifyHash = true };

	private static FileTransferRequest PutContent(ReadOnlyMemory<byte> content, bool overwrite = false) =>
		new() { Direction = FileTransferDirection.Put, RemotePath = "image.bin", Content = content, Overwrite = overwrite, VerifyHash = true };

	private static FileTransferPlan PlanOf(FileTransferRequest request, MemoryCommandSet commandSet, string? root)
	{
		ResolvedDevice device = new("device.example.com", 22, "generic", TransportDescriptor.ForSshLike(), null, "device.example.com:22");
		return FileTransferPlan.ForCommandSet(request, device, commandSet, needsOwnConnection: false, root);
	}

	/// <summary>Makes a device whose only file is <see cref="REMOTE"/> and whose file channel serves it, and that keeps what the channel uploads.</summary>
	private static (MemoryCommandSet CommandSet, ScriptedFileTransferProvider Provider) DeviceHolding(byte[]? content, bool staged = false, bool md5 = false, string? defaultFileSystem = "disk")
	{
		MemoryCommandSet commandSet = new(staged, md5, defaultFileSystem);
		ScriptedFileTransferProvider provider = new() { OnUploaded = (remotePath, uploaded) => commandSet.Files[remotePath] = uploaded };
		if (content is not null)
		{
			commandSet.Files[REMOTE] = content;
			provider.Remote[REMOTE] = content;
		}

		return (commandSet, provider);
	}

	private async Task<DeviceSession> OpenAsync() => await TestSessions.OpenAsync("generic", TestSessions.NewTransport(_time), _time);

	private Task<FileTransferResult> RunAsync(DeviceSession session, ScriptedFileTransferProvider provider, FileTransferPlan plan) =>
		FileTransferService.TransferAsync(session, provider, plan, FileTransferRig.NewEnvironment(_time), Ct);

	private static void SkipUnlessRefusesToRead(string file)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "File modes are a Unix feature.");
		File.SetUnixFileMode(file, UnixFileMode.None);
		bool read = false;
		try
		{
			using (File.OpenRead(file))
			{
				read = true;
			}
		}
		catch (UnauthorizedAccessException ex)
		{
			_ = ex;
		}

		if (read)
		{
			File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
			Assert.Skip("The process may read a file without permission (it runs as a privileged user).");
		}
	}

	private static void SkipUnlessRefusesToWrite(string directory)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "File modes are a Unix feature.");
		string probe = Path.Combine(directory, "probe.tmp");
		File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
		bool written = false;
		try
		{
			File.WriteAllBytes(probe, []);
			written = true;
		}
		catch (UnauthorizedAccessException ex)
		{
			_ = ex;
		}

		File.SetUnixFileMode(directory, OWNER_ALL);
		if (written)
		{
			File.Delete(probe);
			Assert.Skip("The process may write into a directory without permission (it runs as a privileged user).");
		}
	}

	#region Download

	/// <summary>
	/// Verifies that a download over a local file that exists but cannot be read is refused with a fixed text before the channel is used, and leaves the file as it was.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetOverALocalFileThatCannotBeRead_IsRefusedAndLeavesTheFileAlone()
	{
		// Arrange
		using TempDirectory root = new();
		string local = root.WriteFile("image.bin", _older);
		SkipUnlessRefusesToRead(local);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_image);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(Get("image.bin", overwrite: true), commandSet, root.Path);

		// Act
		DeviceFileTransferException failure;
		try
		{
			failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));
		}
		finally
		{
			File.SetUnixFileMode(local, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}

		// Assert
		Assert.Equal("The local file could not be read.", failure.Message);
		Assert.Empty(provider.Calls);
		Assert.Equal(_older, await File.ReadAllBytesAsync(local, Ct));
	}

	/// <summary>
	/// Verifies that a download into a directory that cannot be written is refused with a fixed text before the channel is used, and that nothing is left in the directory.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetIntoADirectoryThatCannotBeWritten_IsRefusedAndLeavesNothingBehind()
	{
		// Arrange
		using TempDirectory root = new();
		string directory = root.Combine("out");
		_ = Directory.CreateDirectory(directory);
		SkipUnlessRefusesToWrite(directory);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_image);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(Get("out/image.bin"), commandSet, root.Path);
		File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);

		// Act
		DeviceFileTransferException failure;
		try
		{
			failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));
		}
		finally
		{
			File.SetUnixFileMode(directory, OWNER_ALL);
		}

		// Assert
		Assert.Equal("The local file could not be written.", failure.Message);
		Assert.Empty(provider.Calls);
		Assert.Empty(Directory.GetFileSystemEntries(directory));
	}

	/// <summary>
	/// Verifies that a file that appears at the destination while the download runs is not replaced (the destination did not exist when the transfer was planned), that the failure is a fixed text, and that
	/// the temporary file is removed.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetWhenTheDestinationAppearsMeanwhile_DoesNotReplaceItAndRemovesTheTemporaryFile()
	{
		// Arrange
		using TempDirectory root = new();
		string racer = root.Combine("image.bin");
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_image);
		provider.BeforeTransfer = async token => await File.WriteAllBytesAsync(racer, _older, token);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(Get("image.bin"), commandSet, root.Path);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));

		// Assert
		Assert.Equal("The downloaded file could not be moved into place.", failure.Message);
		Assert.Equal(_older, await File.ReadAllBytesAsync(racer, Ct));
		Assert.Equal([racer], Directory.GetFileSystemEntries(root.Path));
		_ = Assert.Single(provider.Calls);
	}

	/// <summary>
	/// Verifies that a failed download reports its own failure when the temporary file cannot be removed either, and leaves that file behind (it is named with a random suffix inside the transfer root).
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetThatFailsWhenTheTemporaryFileCannotBeRemoved_ReportsTheTransferFailureAndLeavesTheFile()
	{
		// Arrange
		using TempDirectory root = new();
		string directory = root.Combine("out");
		_ = Directory.CreateDirectory(directory);
		SkipUnlessRefusesToWrite(directory);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_image);
		provider.BeforeTransfer = _ =>
		{
			File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
			return Task.CompletedTask;
		};
		provider.Failure = new DeviceFileTransferException("The SCP download failed.");
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(Get("out/image.bin"), commandSet, root.Path);

		// Act
		DeviceFileTransferException failure;
		try
		{
			failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));
		}
		finally
		{
			File.SetUnixFileMode(directory, OWNER_ALL);
		}

		// Assert
		Assert.Equal("The SCP download failed.", failure.Message);
		string leftover = Path.GetFileName(Assert.Single(Directory.GetFiles(directory)));
		Assert.StartsWith(".nettiller-", leftover, StringComparison.Ordinal);
		Assert.EndsWith(".part", leftover, StringComparison.Ordinal);
	}

	#endregion

	#region Upload

	/// <summary>
	/// Verifies that an upload of a local file that is shorter than it was when the transfer started (it is rewritten while the channel reads it) fails with a fixed text, and that the file the channel
	/// created on the device is removed, because the transfer owns a destination that did not exist.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfALocalFileThatShrinksWhileItIsSent_FailsAndRemovesTheNewFileOnTheDevice()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A file that is being read cannot be rewritten here.");
		using TempDirectory root = new();
		string local = root.WriteFile("image.bin", _image);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null);
		provider.BeforeTransfer = async token => await File.WriteAllBytesAsync(local, _image[..5], token);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile("image.bin"), commandSet, root.Path);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));

		// Assert
		Assert.Equal("The local file changed while it was being sent.", failure.Message);
		Assert.Empty(commandSet.Files);
		Assert.Equal([$"delete:{REMOTE}"], commandSet.Calls);
	}

	/// <summary>
	/// Verifies that an upload over a file that exists on the device, with a local file whose bytes change but not its length while it is sent, fails because the digest of what was sent is not the digest
	/// the decision was made on, and that the failure says the file on the device may be incomplete or replaced, with the cause kept.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfALocalFileThatChangesWhileItIsSent_OverAnExistingFile_FailsAsPossiblyPartial()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A file that is being read cannot be rewritten here.");
		using TempDirectory root = new();
		string local = root.WriteFile("image.bin", _image);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_older);
		provider.BeforeTransfer = async token => await File.WriteAllBytesAsync(local, _changed, token);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile("image.bin", overwrite: true), commandSet, root.Path);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));

		// Assert
		Assert.Equal("The upload failed after it started, and the file at the destination may be incomplete or replaced.", failure.Message);
		Assert.Equal("The local file changed while it was being sent.", failure.InnerException?.Message);
		Assert.Empty(commandSet.Calls);
	}

	/// <summary>
	/// Verifies that an upload of a local file that was removed after the transfer was planned fails with a fixed text before anything is sent or changed on the device.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfALocalFileThatWasRemovedAfterThePlan_FailsBeforeAnythingIsSent()
	{
		// Arrange
		using TempDirectory root = new();
		string local = root.WriteFile("image.bin", _image);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile("image.bin"), commandSet, root.Path);
		File.Delete(local);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));

		// Assert
		Assert.Equal("The local file could not be read.", failure.Message);
		Assert.Empty(provider.Calls);
		Assert.Empty(commandSet.Calls);
	}

	/// <summary>
	/// Verifies that a provider that reads its source synchronously sends a local file byte for byte, and that the upload is verified.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfALocalFileByAProviderThatReadsSynchronously_SendsTheSameBytes()
	{
		// Arrange
		using TempDirectory root = new();
		_ = root.WriteFile("image.bin", _image);
		(MemoryCommandSet commandSet, _) = DeviceHolding(null);
		SynchronousProvider provider = new() { OnUploaded = (remotePath, uploaded) => commandSet.Files[remotePath] = uploaded };
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile("image.bin"), commandSet, root.Path);

		// Act
		FileTransferResult result = await FileTransferService.TransferAsync(session, provider, plan, FileTransferRig.NewEnvironment(_time), Ct);

		// Assert
		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.True(result.Verified);
		Assert.Equal(_image, commandSet.Files[REMOTE]);
	}

	/// <summary>
	/// Verifies that a local file that opens but cannot be read fails with the fixed text while it is sent, however the provider reads it, and that the new destination is removed.
	/// </summary>
	/// <param name="synchronous">Whether the provider reads synchronously.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TransferAsync_PutOfALocalFileThatFailsToReadWhileItIsSent_FailsWithTheFixedText(bool synchronous)
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The file that cannot be read is the memory of the process.");
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider scripted) = DeviceHolding(null);
		IFileTransferProvider provider = synchronous ? new SynchronousProvider() : scripted;
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile(UNREADABLE_FILE), commandSet, UNREADABLE_ROOT);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => FileTransferService.TransferAsync(session, provider, plan, FileTransferRig.NewEnvironment(_time), Ct));

		// Assert
		Assert.Equal("The local file could not be read.", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.Empty(commandSet.Files);
		Assert.Equal([$"delete:{REMOTE}"], commandSet.Calls);
	}

	/// <summary>
	/// Verifies that a local file that cannot be read when its digest is taken, before the decision about an existing destination, fails with the fixed text and leaves the device alone.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfALocalFileThatFailsToReadForItsDigest_SendsNothing()
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The file that cannot be read is the memory of the process.");
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_older);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile(UNREADABLE_FILE, overwrite: true), commandSet, UNREADABLE_ROOT);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));

		// Assert
		Assert.Equal("The local file could not be read.", failure.Message);
		Assert.Empty(provider.Calls);
		Assert.Empty(commandSet.Calls);
		Assert.Equal(_older, commandSet.Files[REMOTE]);
	}

	/// <summary>
	/// Verifies that the content of an upload that is not backed by an array (memory owned by a memory manager) is sent byte for byte.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfContentThatIsNotBackedByAnArray_SendsTheSameBytes()
	{
		// Arrange
		using FileBytes owner = new(_image);
		ReadOnlyMemory<byte> content = owner.Memory;
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutContent(content), commandSet, null);

		// Act
		FileTransferResult result = await RunAsync(session, provider, plan);

		// Assert
		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.True(result.Verified);
		Assert.Equal(_image, Assert.Single(provider.Uploads).Content);
		Assert.Equal(_image, commandSet.Files[REMOTE]);
	}

	/// <summary>
	/// Verifies the upload to a platform that stages: the bytes go to the staging path with the owner-only mode, the hash is read from the staged file, the file is moved into place, and nothing is left staged.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutToAStagingPlatform_UploadsToTheStagingPathVerifiesAndMovesTheFileIntoPlace()
	{
		// Arrange
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null, staged: true);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutContent(_image), commandSet, null);

		// Act
		FileTransferResult result = await RunAsync(session, provider, plan);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_image, commandSet.Files[REMOTE]);
		_ = Assert.Single(commandSet.Files);
		Assert.Equal(["prepare:disk>image.bin.t0k.part", "commit:disk>image.bin.t0k.part"], commandSet.Calls);
		Assert.Equal((FileTransferDirection.Put, "disk>image.bin.t0k.part", (UnixFileMode?)(UnixFileMode.UserRead | UnixFileMode.UserWrite)), Assert.Single(provider.Calls));
	}

	/// <summary>
	/// Verifies that a platform that stages and refuses to prepare the staging place ends the transfer with the refusal and does no cleanup: nothing of this transfer exists on the device, and a directory that was
	/// there already must not be touched.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutToAStagingPlatformThatRefusesToPrepare_FailsWithTheRefusalAndCleansNothingUp()
	{
		// Arrange
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null, staged: true);
		commandSet.PrepareFailure = new DeviceFileTransferException("The staging directory exists.");
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutContent(_image), commandSet, null);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));

		// Assert
		Assert.Equal("The staging directory exists.", failure.Message);
		Assert.Equal(["prepare:disk>image.bin.t0k.part"], commandSet.Calls);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a staged upload that fails on the channel removes the staged file, and that the failure is the one of the channel.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutToAStagingPlatformWhenTheChannelFails_RemovesTheStagedFile()
	{
		// Arrange
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null, staged: true);
		provider.Failure = new DeviceFileTransferException("The SCP upload failed.");
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutContent(_image), commandSet, null);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, plan));

		// Assert
		Assert.Equal("The SCP upload failed.", failure.Message);
		Assert.Equal(["prepare:disk>image.bin.t0k.part", "delete-staged:disk>image.bin.t0k.part"], commandSet.Calls);
		Assert.Empty(commandSet.Files);
	}

	#endregion

	#region Hash algorithm and file system

	/// <summary>
	/// Verifies that an upload to a platform that verifies by MD5 hashes what it sends with MD5 too, and is verified against the digest the device prints (the result still carries the SHA-256 of the content).
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutToAPlatformThatVerifiesByMd5_IsVerifiedAgainstTheMd5OfTheDevice()
	{
		// Arrange
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null, md5: true);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutContent(_image), commandSet, null);

		// Act
		FileTransferResult result = await RunAsync(session, provider, plan);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_image)), result.Sha256);
		Assert.Equal(_image, commandSet.Files[REMOTE]);
	}

	/// <summary>
	/// Verifies that an upload over a different file on a platform that verifies by MD5 compares the MD5 of the source with the digest of the file on the device before it replaces it, and verifies the new file.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOverADifferentFileOnAPlatformThatVerifiesByMd5_ComparesTheDigestsThenReplacesAndVerifies()
	{
		// Arrange
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_older, md5: true);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutContent(_image, overwrite: true), commandSet, null);

		// Act
		FileTransferResult result = await RunAsync(session, provider, plan);

		// Assert
		Assert.True(result.Verified);
		Assert.False(result.Skipped);
		Assert.Equal(_image, commandSet.Files[REMOTE]);
		Assert.Equal(_image, Assert.Single(provider.Uploads).Content);
	}

	/// <summary>
	/// Verifies that a download from a platform that verifies by MD5 hashes what it receives with MD5 too, and is verified against the digest the device prints.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetFromAPlatformThatVerifiesByMd5_IsVerifiedAgainstTheMd5OfTheDevice()
	{
		// Arrange
		using TempDirectory root = new();
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_image, md5: true);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(Get("image.bin"), commandSet, root.Path);

		// Act
		FileTransferResult result = await RunAsync(session, provider, plan);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_image, await File.ReadAllBytesAsync(root.Combine("image.bin"), Ct));
	}

	/// <summary>
	/// Verifies that a platform without a default file system is asked for its file system once, and that the upload goes to the path on the file system it names.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutToAPlatformWithoutADefaultFileSystem_AsksTheDeviceForIt()
	{
		// Arrange
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null, defaultFileSystem: null);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutContent(_image), commandSet, null);

		// Act
		FileTransferResult result = await RunAsync(session, provider, plan);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_image, commandSet.Files[REMOTE]);
		Assert.Equal(1, commandSet.FileSystemDetections);
	}

	#endregion

	/// <summary>A provider that reads the source of an upload synchronously.</summary>
	private sealed class SynchronousProvider : IFileTransferProvider
	{
		public Action<string, byte[]>? OnUploaded { get; init; }

		public string Protocol => "scp";

		[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous read is what this provider is for.")]
		public Task<FileTransferResult> TransferAsync(FileTransferDirection direction, string remotePath, Stream local, UnixFileMode? createMode = null, CancellationToken cancellationToken = default)
		{
			using MemoryStream received = new();
			local.CopyTo(received);
			OnUploaded?.Invoke(remotePath, received.ToArray());
			return Task.FromResult(new FileTransferResult { BytesTransferred = received.Length });
		}
	}

	/// <summary>Memory that a memory manager owns, so that it is not backed by an array the framework can hand out.</summary>
	/// <param name="bytes">The bytes the memory shows.</param>
	private sealed class FileBytes(byte[] bytes) : MemoryManager<byte>
	{
		/// <inheritdoc/>
		public override Span<byte> GetSpan() => bytes;

		/// <inheritdoc/>
		public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

		/// <inheritdoc/>
		public override void Unpin()
		{
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
		}
	}
}
