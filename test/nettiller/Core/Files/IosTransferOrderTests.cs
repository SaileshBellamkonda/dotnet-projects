// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of the order of the checks the file transfer makes on an IOS device before and after an upload, recorded as the list of commands the device receives: the file system, whether the destination exists, the digest
/// of an existing destination (only when it can change the decision), the decision, the free space (only when a transfer will happen), the upload, the digest check, and the cleanup after a failed check.
/// </summary>
/// <remarks>
/// A destination that exists is handled by three rules: a destination that is missing is always transferred; an existing destination whose digest equals the digest of the source is kept, whatever the overwrite flag says;
/// in every other case the overwrite flag decides between a transfer and a refusal.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IosTransferOrderTests
{
	private const string DIR_FILE = "dir flash:/image.bin";

	private const string DIR_SYSTEM = "dir flash:";

	private const string VERIFY_FILE = "verify /md5 flash:/image.bin";

	private const string DELETE_FILE = "delete /force flash:/image.bin";

	private static readonly byte[] _image = Encoding.ASCII.GetBytes("IOS image bytes");

	private static readonly byte[] _other = Encoding.ASCII.GetBytes("a different image");

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static FileTransferRequest Put(bool overwrite = false, bool verify = true) =>
		new()
		{
			Direction = FileTransferDirection.Put,
			RemotePath = "flash:/image.bin",
			Content = _image,
			Overwrite = overwrite,
			VerifyHash = verify,
		};

	private static void ConnectIosDeviceToProvider(IosFileDevice device, ScriptedFileTransferProvider provider) =>
		provider.OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content;

	private async Task<DeviceSession> OpenAsync(IosFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("cisco_ios", transport, _time);
	}

	/// <summary>
	/// Verifies that an existing destination with the same digest is kept whether or not overwriting is allowed: the destination and its digest are asked for, nothing else, the free space is not asked for, and nothing is uploaded.
	/// </summary>
	/// <param name="overwrite">Whether overwriting is allowed.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TransferAsync_PutOverAnIdenticalFile_AsksForTheDestinationAndItsDigestOnly(bool overwrite)
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put(overwrite), null, Ct);

		// Assert
		Assert.Equal([DIR_FILE, VERIFY_FILE], device.Commands);
		Assert.True(result.Skipped);
		Assert.Equal(0, result.BytesTransferred);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that an existing destination with another digest is refused when overwriting is not allowed: the destination and its digest are asked for and nothing else, and nothing is uploaded.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOverADifferentFileWithoutOverwrite_AsksForTheDestinationAndItsDigestThenRefuses()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		device.Files["image.bin"] = _other;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, Put(), null, Ct));

		// Assert
		Assert.Equal([DIR_FILE, VERIFY_FILE], device.Commands);
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.Empty(provider.Calls);
		Assert.Equal(_other, device.Files["image.bin"]);
	}

	/// <summary>
	/// Verifies the whole sequence of an upload over a different existing file when overwriting is allowed: the destination, its digest, the free space, then the digest of the new file.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOverADifferentFileWithOverwrite_ChecksTheDigestBeforeAndAfter()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		device.Files["image.bin"] = _other;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put(overwrite: true), null, Ct);

		// Assert
		Assert.Equal([DIR_FILE, VERIFY_FILE, DIR_SYSTEM, VERIFY_FILE], device.Commands);
		Assert.True(result.Verified);
		Assert.Equal(_image, device.Files["image.bin"]);
	}

	/// <summary>
	/// Verifies that an existing destination is refused without asking for its digest when verification is off and overwriting is not allowed: the digest could not change the decision.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutOverAnExistingFileWithVerificationOffAndNoOverwrite_AsksForTheDestinationOnly()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, Put(verify: false), null, Ct));

		// Assert
		Assert.Equal([DIR_FILE], device.Commands);
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that, with verification off, an upload over an existing file or to a new name asks for the destination and the free space, uploads, and asks for no digest, and that the result is not verified.
	/// </summary>
	/// <param name="destinationExists">Whether the destination exists.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TransferAsync_PutWithVerificationOff_AsksForTheDestinationAndTheFreeSpaceOnly(bool destinationExists)
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		if (destinationExists)
		{
			device.Files["image.bin"] = _other;
		}

		await using DeviceSession session = await OpenAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put(overwrite: destinationExists, verify: false), null, Ct);

		// Assert
		Assert.Equal([DIR_FILE, DIR_SYSTEM], device.Commands);
		Assert.False(result.Verified);
		Assert.Single(provider.Uploads);
	}

	/// <summary>
	/// Verifies the boundary of the free space: a file is refused when the free space is smaller than the file or exactly as large, and accepted when there is one byte more; a refusal comes before the upload.
	/// </summary>
	/// <param name="freeBytes">The free space the device reports.</param>
	/// <param name="accepted">Whether the upload goes ahead.</param>
	[Theory]
	[InlineData(10, false)]
	[InlineData(15, false)]
	[InlineData(16, true)]
	public async Task TransferAsync_PutWithFreeSpaceAtTheBoundary_RefusesOrUploads(int freeBytes, bool accepted)
	{
		// Arrange
		IosFileDevice device = new() { FreeSpaceText = $"{freeBytes} bytes free" };
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenAsync(device);

		string[] expectedCommands = accepted ? [DIR_FILE, DIR_SYSTEM, VERIFY_FILE] : [DIR_FILE, DIR_SYSTEM];

		// Act
		Exception? failure = await Record.ExceptionAsync(() => RunAsync(session, provider, Put(), null, Ct));

		// Assert
		Assert.Equal(accepted, failure is null);
		Assert.Equal(accepted, provider.Uploads.Count == 1);
		Assert.Equal(expectedCommands, device.Commands);
		Assert.True(failure is null || failure is DeviceFileTransferException);
	}

	/// <summary>
	/// Verifies that a footer the reader cannot read stops the transfer before the upload, after the destination and the free space were asked for.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWithAnUnreadableFreeSpaceFooter_ThrowsBeforeUploading()
	{
		// Arrange
		IosFileDevice device = new() { FreeSpaceText = "unknown" };
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, Put(), null, Ct));

		// Assert
		Assert.Equal([DIR_FILE, DIR_SYSTEM], device.Commands);
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a reply to the check of the destination that is neither a missing file nor a listing stops the transfer at once: only the check was sent, and nothing is uploaded.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWhenTheDestinationCheckGetsAnUnrecognisedReply_ThrowsAfterTheCheck()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.On(DIR_FILE + "\n", DIR_FILE + "\r\n% Invalid input detected at '^' marker.\r\n" + device.Script.Prompt);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, Put(), null, Ct));

		// Assert
		Assert.Equal([DIR_FILE + "\n"], transport.Writes.Skip(writesAfterOpen).Where(static write => write != "\n"));
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a digest that differs after the upload fails the transfer and that the file that was just uploaded is deleted with the forced delete, the last command the device receives.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWhoseDigestDiffersAfterTheUpload_DeletesTheUploadedFile()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		device.HashOverrides["image.bin"] = "00000000000000000000000000000000";
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, Put(), null, Ct));

		// Assert
		Assert.Equal([DIR_FILE, DIR_SYSTEM, VERIFY_FILE, DELETE_FILE], device.Commands);
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("00000000000000000000000000000000", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Files);
	}
}
