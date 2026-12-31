// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Files;

public sealed partial class FileTransferServiceLocalFileTests
{
	#region Upload

	/// <summary>
	/// Verifies that an upload of a local file that is shorter than it was when the transfer started (it is rewritten while the channel reads it) fails with a fixed text, and that the file the channel
	/// created on the device is removed, because the transfer owns a destination that did not exist.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfALocalFileThatShrinksWhileItIsSent_FailsAndRemovesTheNewFileOnTheDevice()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The sharing mode keeps Windows writers out; the Windows test covers that.");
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
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The sharing mode keeps Windows writers out; the Windows test covers that.");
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
	/// Verifies that on Windows a local file cannot be rewritten while it is sent, because it is opened for shared reading only, and that what was planned arrives.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOfALocalFileThatIsRewrittenWhileItIsSent_OnWindows_KeepsTheWriterOut()
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Sharing modes keep a writer out on Windows only.");
		using TempDirectory root = new();
		string local = root.WriteFile("image.bin", _image);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(null);
		provider.BeforeTransfer = async token => _ = await Assert.ThrowsAsync<IOException>(() => File.WriteAllBytesAsync(local, _changed, token));
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile("image.bin"), commandSet, root.Path);

		// Act
		FileTransferResult result = await RunAsync(session, provider, plan);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_image, commandSet.Files[REMOTE]);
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
		using TempDirectory root = new();
		using FileStream? holder = UnreadableContent(root, out string transferRoot, out string name);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider scripted) = DeviceHolding(null);
		IFileTransferProvider provider = synchronous ? new SynchronousProvider() : scripted;
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile(name), commandSet, transferRoot);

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
		using TempDirectory root = new();
		using FileStream? holder = UnreadableContent(root, out string transferRoot, out string name);
		(MemoryCommandSet commandSet, ScriptedFileTransferProvider provider) = DeviceHolding(_older);
		await using DeviceSession session = await OpenAsync();
		FileTransferPlan plan = PlanOf(PutFile(name, overwrite: true), commandSet, transferRoot);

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
}
