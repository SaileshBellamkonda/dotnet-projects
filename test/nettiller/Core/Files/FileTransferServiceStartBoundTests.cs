// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests that the transfer service hands the start limit of the environment to a provider that takes one (<see cref="IStartBoundedFileTransferProvider"/>, which the scripted provider is), for both
/// directions, and still moves the bytes through <see cref="IFileTransferProvider.TransferAsync"/> for a provider that does not.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferServiceStartBoundTests
{
	private static readonly byte[] _image = Encoding.ASCII.GetBytes("IOS image bytes");

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenIosAsync(IosFileDevice device) => await TestSessions.OpenAsync("cisco_ios", device.Attach(_time), _time);

	[Fact]
	public async Task TransferAsync_Put_HandsTheStartTimeoutOfTheEnvironmentToABoundedProvider()
	{
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new() { OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content };
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferEnvironment environment = new() { Time = _time, StartTimeout = TimeSpan.FromSeconds(7) };

		FileTransferResult result = await RunAsync(session, provider, new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = "flash:/image.bin", Content = _image }, null, environment, Ct);

		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.Equal([TimeSpan.FromSeconds(7)], provider.StartTimeouts);
		Assert.Equal(_image, Assert.Single(provider.Uploads).Content);
	}

	[Fact]
	public async Task TransferAsync_Get_HandsTheStartTimeoutOfTheEnvironmentToABoundedProvider()
	{
		using TempDirectory root = new();
		IosFileDevice device = new();
		device.Files["image.bin"] = _image;
		ScriptedFileTransferProvider provider = new();
		provider.Remote["flash:/image.bin"] = _image;
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferEnvironment environment = new() { Time = _time, StartTimeout = TimeSpan.FromSeconds(11) };

		FileTransferResult result = await RunAsync(session, provider, new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "flash:/image.bin", LocalPath = "image.bin" }, root.Path, environment, Ct);

		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.Equal([TimeSpan.FromSeconds(11)], provider.StartTimeouts);
		Assert.Equal(_image, await File.ReadAllBytesAsync(root.Combine("image.bin"), Ct));
	}

	[Fact]
	public async Task TransferAsync_WithAProviderThatTakesNoStartTimeout_UsesTheOrdinaryCall()
	{
		IosFileDevice device = new();
		ScriptedFileTransferProvider inner = new() { OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content };
		PlainProvider provider = new(inner);
		await using DeviceSession session = await OpenIosAsync(device);

		FileTransferResult result = await RunAsync(session, provider, new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = "flash:/image.bin", Content = _image }, null, Ct);

		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.Equal((FileTransferDirection.Put, "flash:/image.bin", (UnixFileMode?)null), Assert.Single(inner.Calls));
		Assert.Empty(inner.StartTimeouts);
	}

	[Fact]
	public void TheStartTimeoutOfTheEnvironment_IsThirtySecondsByDefault()
	{
		Assert.Equal(TimeSpan.FromSeconds(30), new FileTransferEnvironment().StartTimeout);
		Assert.Equal(TimeSpan.FromSeconds(30), FileTransferEnvironment.Default.StartTimeout);
	}

	/// <summary>A provider that does not take the start limit: it moves the bytes through a scripted provider, by the ordinary call only.</summary>
	private sealed class PlainProvider(ScriptedFileTransferProvider inner) : IFileTransferProvider
	{
		public string Protocol => inner.Protocol;

		public Task<FileTransferResult> TransferAsync(FileTransferDirection direction, string remotePath, Stream local, UnixFileMode? createMode = null, CancellationToken cancellationToken = default) =>
			inner.TransferAsync(direction, remotePath, local, createMode, cancellationToken);
	}
}
