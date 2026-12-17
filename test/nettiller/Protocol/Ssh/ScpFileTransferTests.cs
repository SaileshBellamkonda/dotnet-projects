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

/// <summary>
/// The SCP codec against the in-process server, which plays the device side of the protocol: the bytes it sends and accepts, what it refuses, how it breaks, and that cancelling leaves no channel open.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the content reproducible; nothing here is security related.")]
public sealed partial class ScpFileTransferTests
{
	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region Upload

	[Fact]
	public async Task Put_SendsTheHeaderTheDataAndTheTrailingZero_AndReportsTheBytes()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream content = new(_archive);

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/backup.tgz", content, null, Ct);

		Assert.Equal(_archive.Length, result.BytesTransferred);
		ReceivedFile received = Assert.Single(rig.Script.Uploads);
		Assert.Equal("/var/tmp/backup.tgz", received.Path);
		Assert.Equal("C0644 13 backup.tgz", received.Header);
		Assert.Equal(_archive, received.Content);
		Assert.Equal(0, received.Trailer);
		Assert.Equal(["scp -t /var/tmp/backup.tgz"], rig.Server.ExecRequests);
	}

	[Fact]
	public async Task Put_WithACreateMode_AnnouncesTheMode()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream content = new(_archive);

		_ = await rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/.nettiller-t0k.part/upload", content, UnixFileMode.UserRead | UnixFileMode.UserWrite, Ct);

		Assert.Equal("C0600 13 upload", Assert.Single(rig.Script.Uploads).Header);
	}

	[Fact]
	public async Task Put_OfAnEmptyFile_SendsOnlyTheHeaderAndTheTrailer()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream content = new();

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/empty.bin", content, null, Ct);

		Assert.Equal(0, result.BytesTransferred);
		ReceivedFile received = Assert.Single(rig.Script.Uploads);
		Assert.Equal("C0644 0 empty.bin", received.Header);
		Assert.Empty(received.Content);
	}

	[Fact]
	public async Task Put_OfALargeFile_MovesEveryBlockInOrder()
	{
		byte[] large = new byte[ScpTransfer.BLOCK_SIZE * 40 + 123];
		new Random(7).NextBytes(large);
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream content = new(large);

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/large.bin", content, null, Ct);

		Assert.Equal(large.Length, result.BytesTransferred);
		Assert.Equal(SHA256.HashData(large), SHA256.HashData(Assert.Single(rig.Script.Uploads).Content));
	}

	[Fact]
	public async Task Put_FromAStreamThatIsNotAtItsStart_SendsTheRest()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream content = new(_archive) { Position = 8 };

		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/rest.bin", content, null, Ct);

		Assert.Equal(_archive.Length - 8, result.BytesTransferred);
		Assert.Equal(_archive[8..], Assert.Single(rig.Script.Uploads).Content);
	}

	[Theory]
	[InlineData("/var/tmp/it's here.bin", "scp -t '/var/tmp/it'\\''s here.bin'")]
	[InlineData("/var/tmp/$(reboot);x", "scp -t '/var/tmp/$(reboot);x'")]
	public async Task Put_QuotesAPathThatNeedsIt_AndTheDeviceReadsTheSameWord(string path, string expectedCommand)
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream content = new(_archive);

		_ = await rig.Provider.TransferAsync(FileTransferDirection.Put, path, content, null, Ct);

		Assert.Equal([expectedCommand], rig.Server.ExecRequests);
		Assert.Equal(path, Assert.Single(rig.Script.Uploads).Path);
	}

	[Fact]
	public async Task Put_WhenTheDeviceKeepsTheChannelOpenAfterTheLastAcknowledgement_StillSucceeds()
	{
		// Arrange
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.NeverClose);
		using MemoryStream local = new((byte[])[1, 2, 3]);

		// Act
		FileTransferResult result = await rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/open.bin", local, null, Ct);

		// Assert
		Assert.Equal(3, result.BytesTransferred);
		Assert.Equal([1, 2, 3], Assert.Single(rig.Script.Uploads).Content);
	}

	[Fact]
	public async Task Put_WhenTheDeviceRefusesAtTheStart_FailsWithAFixedMessage()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.RefuseAtStart);
		using MemoryStream content = new(_archive);

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The device refused the transfer.", exception.Message);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Theory]
	[InlineData(nameof(ScpFault.RefuseAfterHeader))]
	[InlineData(nameof(ScpFault.RefuseAtEnd))]
	public async Task Put_WhenTheDeviceRefusesLater_FailsWithTheSameMessage_AndStoresNothing(string fault)
	{
		await using Rig rig = await Rig.StartAsync(Ct, Enum.Parse<ScpFault>(fault));
		using MemoryStream content = new(_archive);

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The device refused the transfer.", exception.Message);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		Assert.Empty(rig.Script.Uploads);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Put_WhenTheDeviceHasNoScp_NamesTheMissingServer()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.CloseAtStart);
		using MemoryStream content = new(_archive);

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The device has no SCP server.", exception.Message);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Put_WhenTheCommandEndsWithAnotherStatus_SaysTheChannelEnded()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.CloseAtStart);
		rig.Script.ExitStatus = 1;
		using MemoryStream content = new(_archive);

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The device ended the channel before the transfer started.", exception.Message);
	}

	[Fact]
	public async Task Put_WhenTheDeviceAnswersWithText_IsNotTheProtocol_AndTheTextIsNotInTheMessage()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.GarbageAtStart);
		using MemoryStream content = new(_archive);

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The device did not answer in the SCP protocol.", exception.Message);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Put_WhenTheContentIsShorterThanItsLength_Fails()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		await using StubStream content = new(_archive) { ReportedLength = _archive.Length + 10 };

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The local content is shorter than it was announced.", exception.Message);
		Assert.Empty(rig.Script.Uploads);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Put_WhenTheContentIsLongerThanItsLength_FailsBeforeTheDeviceIsTold()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		await using StubStream content = new(_archive) { ReportedLength = _archive.Length - 3 };

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The local content is longer than it was announced.", exception.Message);
		Assert.Empty(rig.Script.Uploads);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Put_WhenReadingTheContentFails_ReportsAFixedMessageWithoutThePath()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		await using StubStream content = new(_archive) { ReadFailure = new IOException("Cannot read /secret/path/file.bin") };

		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Equal("The SCP upload failed. The local content could not be read.", exception.Message);
		Assert.DoesNotContain("secret", exception.ToString(), StringComparison.Ordinal);
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task Put_FromAStreamWithoutALength_IsRefusedBeforeAnythingIsOpened()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		await using StubStream content = new(_archive) { ReportedLength = null };

		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/var/tmp/a.bin", content, null, Ct));

		Assert.Empty(rig.Server.ExecRequests);
	}

	#endregion

	#region Cancellation and channels

	[Theory]
	[InlineData(FileTransferDirection.Put)]
	[InlineData(FileTransferDirection.Get)]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task Cancelling_WhileTheDeviceStalls_EndsTheTransferWithinOneSecond_AndClosesTheChannel(FileTransferDirection direction)
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.StallAfterBytes);
		rig.Script.StallAfterBytes = 2048;
		byte[] content = new byte[64 * 1024];
		rig.Script.Files["/srv/stall.bin"] = content;
		using MemoryStream local = direction == FileTransferDirection.Put ? new MemoryStream(content) : new MemoryStream();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(direction, "/srv/stall.bin", local, null, cancellation.Token);
		await Rig.WaitUntilAsync(() => rig.Script.ReadyChannels == 1);
		await Task.Delay(TimeSpan.FromMilliseconds(200), Ct);
		Assert.False(transfer.IsCompleted);
		Stopwatch stopwatch = Stopwatch.StartNew();
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer);
		TimeSpan toCancel = stopwatch.Elapsed;
		await rig.AssertNoChannelStaysOpenAsync();

		Assert.True(toCancel < TimeSpan.FromSeconds(1), $"The cancellation took {toCancel.TotalMilliseconds:0} ms.");
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task Cancelling_WhileTheDeviceSaysNothing_EndsTheTransferWithinOneSecond()
	{
		await using Rig rig = await Rig.StartAsync(Ct, ScpFault.Hold);
		using MemoryStream local = new(_archive);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		Task<FileTransferResult> transfer = rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/hold.bin", local, null, cancellation.Token);
		await Rig.WaitUntilAsync(() => rig.Server.ExecRequests.Count == 1);
		Stopwatch stopwatch = Stopwatch.StartNew();
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer);

		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"The cancellation took {stopwatch.Elapsed.TotalMilliseconds:0} ms.");
		await rig.AssertNoChannelStaysOpenAsync();
	}

	[Fact]
	public async Task AToken_ThatIsCancelledAlready_OpensNothing()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream local = new(_archive);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/a.bin", local, null, cancellation.Token));

		Assert.Empty(rig.Server.ExecRequests);
	}

	[Fact]
	public async Task WhenTheConnectionHasNoRoomForAChannel_TheBusyFailureIsKept_AndNothingStaysOpen()
	{
		await using Rig rig = await Rig.StartAsync(Ct, configure: static options => options.MaxConcurrentChannels = 1);
		using MemoryStream local = new(_archive);

		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/a.bin", local, null, Ct));

		Assert.Empty(rig.Server.ExecRequests);
	}

	[Fact]
	public async Task ATransfer_ReturnsItsChannelToTheBudget_SoTheNextOneRuns()
	{
		await using Rig rig = await Rig.StartAsync(Ct, configure: static options => options.MaxConcurrentChannels = 2);

		for (int i = 0; i < 4; i++)
		{
			using MemoryStream local = new(_archive);
			_ = await rig.Provider.TransferAsync(FileTransferDirection.Put, $"/srv/a{i}.bin", local, null, Ct);
		}

		Assert.Equal(4, rig.Script.Uploads.Count);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The transfer is awaited before the test ends.")]
	public async Task TwoTransfers_OnOneConnection_RunAtTheSameTime()
	{
		await using Rig rig = await Rig.StartAsync(Ct, configure: static options => options.MaxConcurrentChannels = 3);
		using MemoryStream first = new(_archive);
		using MemoryStream second = new(_archive);

		Task<FileTransferResult>[] transfers =
		[
			rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/first.bin", first, null, Ct),
			rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/second.bin", second, null, Ct),
		];
		_ = await Task.WhenAll(transfers);

		Assert.Equal(["/srv/first.bin", "/srv/second.bin"], rig.Script.Uploads.Select(static upload => upload.Path).Order(StringComparer.Ordinal));
	}

	#endregion

	#region Arguments

	[Fact]
	public async Task Arguments_AreChecked_BeforeAnythingIsOpened()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		using MemoryStream local = new(_archive);
		using MemoryStream readOnly = new(_archive, writable: false);
		await using StubStream writeOnly = new(_archive) { Readable = false };

		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, " ", local, null, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/a.bin", null!, null, Ct));
		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rig.Provider.TransferAsync((FileTransferDirection)9, "/srv/a.bin", local, null, Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Provider.TransferAsync(FileTransferDirection.Get, "/srv/a.bin", readOnly, null, Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/a.bin", writeOnly, null, Ct));
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "-oProxyCommand=x", local, null, Ct));
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Provider.TransferAsync(FileTransferDirection.Put, "/srv/a\nb.bin", local, null, Ct));

		Assert.Empty(rig.Server.ExecRequests);
		Assert.Equal("scp", rig.Provider.Protocol);
	}

	[Fact]
	public void TheConstructor_RefusesNulls()
	{
		_ = Assert.Throws<ArgumentNullException>(() => new ScpFileTransferProvider(null!, TimeProvider.System));
		_ = Assert.Throws<ArgumentNullException>(() => new ScpFileTransferProvider(new NoExecChannels(), null!));
	}

	[Fact]
	public async Task AConnectionThatCannotRunCommands_IsUnsupported_WithoutOpeningAnything()
	{
		ScpFileTransferProvider provider = new(new NoExecChannels(), TimeProvider.System);
		using MemoryStream local = new(_archive);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.TransferAsync(FileTransferDirection.Put, "/srv/a.bin", local, null, Ct));
	}

	#endregion

	#region Capability and registration

	[Fact]
	public async Task TheCapabilityProvider_OffersTheCodecForThisTransport_AndNothingForOthers()
	{
		await using Rig rig = await Rig.StartAsync(Ct);
		ScpCapabilityProvider capability = new();

		IFileTransferProvider? ours = await capability.TryProvideAsync(new TransportContext(rig.Transport), Ct);
		await using ForeignTransport foreignTransport = new();
		IFileTransferProvider? foreign = await capability.TryProvideAsync(new TransportContext(foreignTransport), Ct);

		Assert.IsType<ScpFileTransferProvider>(ours);
		Assert.Equal("scp", ours.Protocol);
		Assert.Null(foreign);
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await capability.TryProvideAsync(null!, Ct));
	}

	[Fact]
	public void UseSshProtocol_RegistersTheCodecAsAFileChannel_OnceForEveryDomain()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.UseSshProtocol();
		_ = builder.UseSshProtocol();
		_ = services.AddNetTiller(serviceKey: "lab").UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceCapabilityProvider<IFileTransferProvider> registered = Assert.Single(provider.GetServices<IDeviceCapabilityProvider<IFileTransferProvider>>());

		Assert.IsType<ScpCapabilityProvider>(registered);
	}

	#endregion
}
