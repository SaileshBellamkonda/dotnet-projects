// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Security.Cryptography;

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Files;

using static GoldBull.NetTiller.Protocol.Ssh.ScpScript;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class ScpFileTransferTests
{
	#region Download

	[Fact]
	public async Task Get_ReadsTheHeaderTheDataAndTheStatus_AndAcknowledgesEachStep()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		using MemoryStream local = new();

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct);

		Assert.Equal(_archive.Length, result.BytesTransferred);
		Assert.Equal(_archive, local.ToArray());
		Assert.Equal(["scp -f /srv/backup.tgz"], rig.Server.ExecRequests);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_OfALargeFile_WritesEveryBlockInOrder()
	{
		byte[] large = new byte[ScpTransfer.BLOCK_SIZE * 40 + 77];
		new Random(11).NextBytes(large);
		await using Rig rig = await Rig.StartAsync(Ct);
		rig.Script.Files["/srv/large.bin"] = large;
		using MemoryStream local = new();

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/large.bin", local, null, Ct);

		Assert.Equal(large.Length, result.BytesTransferred);
		Assert.Equal(SHA256.HashData(large), SHA256.HashData(local.ToArray()));
	}

	[Fact]
	public async Task Get_OfAnEmptyFile_WritesNothing()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		rig.Script.Files["/srv/empty.bin"] = [];
		using MemoryStream local = new();

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/empty.bin", local, null, Ct);

		Assert.Equal(0, result.BytesTransferred);
		Assert.Empty(local.ToArray());
	}

	[Fact]
	public async Task Get_WithATimeLineFirst_AcknowledgesItAndReadsTheFile()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.TimeLineFirst);
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		using MemoryStream local = new();

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct);

		Assert.Equal(_archive, local.ToArray());
		Assert.Equal(_archive.Length, result.BytesTransferred);
	}

	[Fact]
	public async Task Get_OfAMissingFile_FailsWithAFixedMessage()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream local = new();

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/missing.bin", local, null, Ct));

		Assert.Equal("The SCP download failed. The device refused the transfer.", exception.Message);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, local.Length);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_WhenTheDeviceRefusesBeforeTheClientSaidAnything_FailsWithTheRefusal()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.RefuseAtStart);
		using MemoryStream local = new();

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal("The SCP download failed. The device refused the transfer.", exception.Message);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_WhenTheDeviceHasNoScp_NamesTheMissingServer()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.CloseAtStart);
		using MemoryStream local = new();

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal("The SCP download failed. The device has no SCP server.", exception.Message);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_WhenTheStatusAfterTheDataIsAnError_Fails()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.RefuseAtEnd);
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		using MemoryStream local = new();

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal("The SCP download failed. The device refused the transfer.", exception.Message);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Theory]
	[InlineData(nameof(ScpFault.BadTimeLine), "The SCP download failed. The device sent a time line that was not understood.")]
	[InlineData(nameof(ScpFault.CutHeader), "The SCP download failed. The device ended the channel in the middle of a line.")]
	[InlineData(nameof(ScpFault.BadHeader), "The SCP download failed. The device sent a file header that was not understood.")]
	[InlineData(nameof(ScpFault.DirectoryHeader), "The SCP download failed. The remote path is a directory.")]
	[InlineData(nameof(ScpFault.LongLine), "The SCP download failed. The device sent a line that is too long.")]
	[InlineData(nameof(ScpFault.GarbageAtStart), "The SCP download failed. The device did not answer in the SCP protocol.")]
	public async Task Get_WhenTheHeaderIsNotAFile_FailsAndTheDeviceTextStaysOut(string fault, string expected)
	{
		await using Rig rig = await Rig.StartAsync(Ct, Enum.Parse<ScpFault>(fault));
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		using MemoryStream local = new();

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal(expected, exception.Message);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_WhenTheChannelEndsBeforeTheAnnouncedSize_FailsAndKeepsWhatArrived()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.ShortData);
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		using MemoryStream local = new();

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal("The SCP download failed. The device ended the channel before the whole file arrived.", exception.Message);
		Assert.True(local.Length < _archive.Length);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_WhenThePathNamesMoreThanOneFile_Fails()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.TwoFiles);
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		using MemoryStream local = new();

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal("The SCP download failed. The remote path names more than one file.", exception.Message);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_WhenTheLocalStreamRefusesTheData_PropagatesItsException()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		await using StubStream local = new([]) { WriteFailure = new DeviceFileTransferException("The device sent more data than the file holds.") };

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal("The device sent more data than the file holds.", exception.Message);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Get_WhenWritingLocallyFails_ReportsAFixedMessageWithoutThePath()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		rig.Script.Files["/srv/backup.tgz"] = _archive;
		await using StubStream local = new([]) { WriteFailure = new IOException("Disk full at /secret/path") };

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/backup.tgz", local, null, Ct));

		Assert.Equal("The SCP download failed. The local content could not be written.", exception.Message);
		Assert.DoesNotContain("secret", exception.ToString(), StringComparison.Ordinal);
	}

	#endregion
}
