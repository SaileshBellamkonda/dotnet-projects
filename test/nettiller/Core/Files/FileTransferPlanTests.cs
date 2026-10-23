// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of the pre-flight of a file transfer: everything that is refused before a credential is looked up or a connection is opened.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferPlanTests
{
	private static readonly byte[] _content = Encoding.ASCII.GetBytes("archive bytes");

	private static FileTransferRequest Put(string remotePath, string? fileSystem = null) =>
		new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = _content, FileSystem = fileSystem };

	private static FileTransferRequest Get(string remotePath, string localPath) =>
		new() { Direction = FileTransferDirection.Get, RemotePath = remotePath, LocalPath = localPath };

	/// <summary>
	/// Verifies the shape rules: an upload needs exactly one source, a download needs a local path and no inline content, a blank remote path and an undefined direction are refused.
	/// </summary>
	[Fact]
	public void ValidateShape_WithAnInvalidShape_ThrowsArgumentException()
	{
		// Arrange
		FileTransferRequest[] invalid =
		[
			Put("flash:/image.bin") with { Content = null },
			Put("flash:/image.bin") with { LocalPath = "image.bin" },
			Get("flash:/image.bin", "image.bin") with { Content = _content },
			Get("flash:/image.bin", "image.bin") with { LocalPath = null },
			Put("flash:/image.bin") with { Direction = (FileTransferDirection)99 },
			Put(" "),
		];

		// Act & Assert
		foreach (FileTransferRequest request in invalid)
		{
			_ = Assert.Throws<ArgumentException>(() => FileTransferPlan.ValidateShape(request));
			_ = Assert.Throws<ArgumentException>(() => PlanFor(request, "cisco_ios", null));
		}

		_ = Assert.Throws<ArgumentNullException>(() => FileTransferPlan.ValidateShape(null!));
	}

	/// <summary>
	/// Verifies that a device whose session protocol has no file channel (the Telnet-like descriptor) is refused with the fixed message that points at the <c>Use...Protocol</c> verbs, whatever else is wrong with the request.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("linux")]
	public void Create_OverAProtocolWithoutAFileChannel_ThrowsUnsupported(string deviceType)
	{
		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(() => PlanFor(Put("flash:/image.bin"), deviceType, null, TransportDescriptor.ForTelnetLike()));

		// Assert
		Assert.Equal("File transfer is not supported over the session protocol of this credential domain, which has no file channel. Select a protocol that carries one with the matching Use...Protocol verb.", exception.Message);
	}

	/// <summary>
	/// Verifies that a session protocol the library does not know is not refused by the plan: whether its connection carries a file channel is known only when the connection is open, and the capability providers
	/// that serve it decide then (a protocol whose descriptor says it has no file channel is refused here).
	/// </summary>
	[Fact]
	public void Create_OverACustomProtocol_IsLeftToTheCapabilityProviders()
	{
		// Act
		FileTransferPlan plan = PlanFor(Put("/var/tmp/image.bin"), "linux", null, CustomTransport.Protocol);

		// Assert
		Assert.Equal("linux", plan.CommandSet.Name);
		Assert.Equal("/var/tmp/image.bin", plan.Path);
	}

	/// <summary>
	/// Verifies that a platform without a file transfer command set is refused with its device type.
	/// </summary>
	[Fact]
	public void Create_ForAPlatformWithoutFileTransfer_ThrowsUnsupported()
	{
		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(() => PlanFor(Put("image.bin"), "cisco_xr", null));

		// Assert
		Assert.Equal("File transfer is not supported for device type 'cisco_xr'.", exception.Message);
	}

	/// <summary>
	/// Verifies that the plan needs a connection of its own exactly for the platforms that accept no further channel on the connection of the shell.
	/// </summary>
	[Theory]
	[InlineData("linux", false)]
	[InlineData("cisco_ios", true)]
	public void Create_ReportsWhetherTheFileChannelNeedsItsOwnConnection(string deviceType, bool needsOwnConnection)
	{
		// Act
		FileTransferPlan plan = PlanFor(Put("backup.tgz"), deviceType, null);

		// Assert
		Assert.Equal(needsOwnConnection, plan.NeedsOwnConnection);
		Assert.Equal(deviceType, plan.DeviceType);
	}

	/// <summary>
	/// Verifies how the remote path is split: a file system in the path, an explicit file system, and the platform default or the device decision when there is none.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", "flash:/image.bin", null, "flash:", "image.bin")]
	[InlineData("cisco_ios", "image.bin", null, null, "image.bin")]
	[InlineData("cisco_ios", "image.bin", "flash:", "flash:", "image.bin")]
	[InlineData("cisco_ios", "flash:/image.bin", "flash:", "flash:", "image.bin")]
	[InlineData("linux", "/srv/backup.tgz", null, "", "/srv/backup.tgz")]
	[InlineData("linux", "backup.tgz", null, null, "backup.tgz")]
	public void Create_SplitsTheRemotePath(string deviceType, string remotePath, string? fileSystem, string? expectedFileSystem, string expectedPath)
	{
		// Act
		FileTransferPlan plan = PlanFor(Put(remotePath, fileSystem), deviceType, null);

		// Assert
		Assert.Equal(expectedFileSystem, plan.FileSystem);
		Assert.Equal(expectedPath, plan.Path);
	}

	/// <summary>
	/// Verifies that remote paths that could inject text into a command or a file channel are refused by the plan, so that nothing is sent.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", "flash:/image.bin\nreload")]
	[InlineData("cisco_ios", "flash:/image.bin | include x")]
	[InlineData("cisco_ios", "flash:/imag e.bin")]
	[InlineData("cisco_ios", "flash:/image.bin\n")]
	[InlineData("linux", "/var/tmp/back\\slash.bin")]
	[InlineData("linux", "/var/tmp/line\nbreak")]
	public void Create_WithAnUnsafeRemotePath_ThrowsFileTransferException(string deviceType, string remotePath)
	{
		// Act
		DeviceFileTransferException exception = Assert.Throws<DeviceFileTransferException>(() => PlanFor(Put(remotePath), deviceType, null));

		// Assert
		Assert.DoesNotContain("image.bin", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an upload from a local path needs a transfer root and a file inside it, and that inline content needs neither.
	/// </summary>
	[Fact]
	public void Create_ForAnUploadFromAPath_ConfinesItToTheRoot()
	{
		// Arrange
		using TempDirectory root = new();
		string expected = root.WriteFile("images/image.bin", _content);
		FileTransferRequest fromPath = new() { Direction = FileTransferDirection.Put, RemotePath = "flash:/image.bin", LocalPath = "images/image.bin" };

		// Act
		FileTransferPlan plan = PlanFor(fromPath, "cisco_ios", root.Path);
		DeviceFileTransferException noRoot = Assert.Throws<DeviceFileTransferException>(() => PlanFor(fromPath, "cisco_ios", null));
		DeviceFileTransferException missing = Assert.Throws<DeviceFileTransferException>(() => PlanFor(fromPath with { LocalPath = "missing.bin" }, "cisco_ios", root.Path));
		FileTransferPlan inline = PlanFor(Put("flash:/image.bin"), "cisco_ios", null);

		// Assert
		Assert.Equal(Path.GetFullPath(expected), plan.LocalSource);
		Assert.Null(plan.LocalTarget);
		Assert.Contains("no file transfer root", noRoot.Message, StringComparison.Ordinal);
		Assert.Contains("not found", missing.Message, StringComparison.Ordinal);
		Assert.Null(inline.LocalSource);
	}

	/// <summary>
	/// Verifies that local paths that leave the root are refused for an upload and for a download.
	/// </summary>
	[Theory]
	[InlineData("../outside.bin")]
	[InlineData("images/../../outside.bin")]
	[InlineData("/etc/passwd")]
	[InlineData("bad\0name.bin")]
	public void Create_WithALocalPathOutsideTheRoot_ThrowsFileTransferException(string localPath)
	{
		// Arrange
		using TempDirectory root = new();

		// Act & Assert
		_ = Assert.Throws<DeviceFileTransferException>(() => PlanFor(new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = "flash:/image.bin", LocalPath = localPath }, "cisco_ios", root.Path));
		_ = Assert.Throws<DeviceFileTransferException>(() => PlanFor(Get("flash:/image.bin", localPath), "cisco_ios", root.Path));
	}

	/// <summary>
	/// Verifies that a download resolves to a destination below the root and records whether a file is already there.
	/// </summary>
	[Fact]
	public void Create_ForADownload_ResolvesTheDestination()
	{
		// Arrange
		using TempDirectory root = new();
		string existing = root.WriteFile("existing.bin", _content);

		// Act
		FileTransferPlan fresh = PlanFor(Get("flash:/image.bin", "image.bin"), "cisco_ios", root.Path);
		FileTransferPlan replacing = PlanFor(Get("flash:/image.bin", "existing.bin"), "cisco_ios", root.Path);
		DeviceFileTransferException noRoot = Assert.Throws<DeviceFileTransferException>(() => PlanFor(Get("flash:/image.bin", "image.bin"), "cisco_ios", null));
		_ = Assert.Throws<DeviceFileTransferException>(() => PlanFor(Get("flash:/image.bin", "missing-dir/image.bin"), "cisco_ios", root.Path));

		// Assert
		Assert.Equal(Path.GetFullPath(root.Combine("image.bin")), fresh.LocalTarget!.Value.FullPath);
		Assert.False(fresh.LocalTarget.Value.Exists);
		Assert.Equal(Path.GetFullPath(existing), replacing.LocalTarget!.Value.FullPath);
		Assert.True(replacing.LocalTarget.Value.Exists);
		Assert.Null(fresh.LocalSource);
		Assert.Contains("no file transfer root", noRoot.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the full remote path is checked in the form it will reach the shell and the file channel.
	/// </summary>
	[Fact]
	public void ValidateFullPath_JoinsAndChecksThePath()
	{
		// Arrange
		AllDrivers.Registry.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? ios);
		AllDrivers.Registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? linux);

		// Act & Assert
		Assert.Equal("flash:/image.bin", FileTransferPlan.ValidateFullPath(ios!, "flash:", "image.bin"));
		Assert.Equal("/var/tmp/backup.tgz", FileTransferPlan.ValidateFullPath(linux!, "/var/tmp", "backup.tgz"));
		_ = Assert.Throws<DeviceFileTransferException>(() => FileTransferPlan.ValidateFullPath(ios!, "flash:", "image.bin\nreload"));
		_ = Assert.Throws<ArgumentException>(() => FileTransferPlan.ValidateFullPath(ios!, "flash:", " "));
	}

	/// <summary>
	/// Verifies that the plan uses the command set the registry holds under the name of the descriptor: the path is split, joined, and checked by that set, and the file channel needs its own connection when the descriptor
	/// does not accept further channels.
	/// </summary>
	[Fact]
	public void Create_WithACommandSetInTheRegistry_UsesItForTheRemotePath()
	{
		// Arrange
		PlainCommandSet acme = new("acme_files");
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().AddFileTransferCommandSet(acme).Build();
		PlatformDescriptor shared = new() { Name = "acme_os", FileTransferPlatform = "acme_files", SupportsMultipleChannels = true };
		PlatformDescriptor single = shared with { SupportsMultipleChannels = false };

		// Act
		FileTransferPlan onFileSystem = PlanFor(Put("flash>image.bin"), "acme_os", shared, registry, null);
		FileTransferPlan onDefault = PlanFor(Put("image.bin"), "acme_os", single, registry, null);

		// Assert
		Assert.Same(acme, onFileSystem.CommandSet);
		Assert.Equal("flash", onFileSystem.FileSystem);
		Assert.Equal("image.bin", onFileSystem.Path);
		Assert.False(onFileSystem.NeedsOwnConnection);
		Assert.Null(onDefault.FileSystem);
		Assert.True(onDefault.NeedsOwnConnection);
		Assert.Equal("acme_os", onDefault.DeviceType);
	}

	/// <summary>
	/// Verifies that the rules of the registered command set decide which remote path is refused, before anything is sent to a device.
	/// </summary>
	[Fact]
	public void Create_WithAPathTheRegisteredCommandSetRefuses_ThrowsFileTransferException()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().AddFileTransferCommandSet(new PlainCommandSet("acme_files")).Build();
		PlatformDescriptor descriptor = new() { Name = "acme_os", FileTransferPlatform = "acme_files" };

		// Act
		DeviceFileTransferException refused = Assert.Throws<DeviceFileTransferException>(() => PlanFor(Put("flash>image!.bin"), "acme_os", descriptor, registry, null));

		// Assert
		Assert.Equal("The remote path contains an exclamation mark.", refused.Message);
	}

	/// <summary>
	/// Verifies that a descriptor whose command set the registry does not hold is refused as unsupported with the same message as a platform without file transfer: no name, a name nobody registered, and a name
	/// that only another registry holds.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("unknown_files")]
	[InlineData("acme_files")]
	public void Create_WithACommandSetTheRegistryDoesNotHold_ThrowsUnsupported(string? name)
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", FileTransferPlatform = name };

		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(() => PlanFor(Put("image.bin"), "acme_os", descriptor, AllDrivers.Registry, null));

		// Assert
		Assert.Equal("File transfer is not supported for device type 'acme_os'.", exception.Message);
	}

	/// <summary>
	/// Verifies that the registry is required.
	/// </summary>
	[Fact]
	public void Create_WithoutARegistry_ThrowsArgumentNullException()
	{
		// Arrange
		ResolvedDevice device = new("device.example.com", 22, "acme_os", TransportDescriptor.ForSshLike(), null, "device.example.com:22");
		PlatformDescriptor descriptor = new() { Name = "acme_os", FileTransferPlatform = "acme_files" };

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => FileTransferPlan.Create(Put("image.bin"), device, descriptor, null!, null));
	}

	/// <summary>
	/// Verifies that a transfer planned with a command set from the registry runs that command set on the session: the checks come from it, and the bytes go to the path it built.
	/// </summary>
	[Fact]
	public async Task Create_ThenTransferAsync_WithACommandSetInTheRegistry_RunsTheCommandSetOfThePlugin()
	{
		// Arrange
		ManualTimeProvider time = new();
		PlainCommandSet acme = new("acme_files");
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().AddFileTransferCommandSet(acme).Build();
		PlatformDescriptor descriptor = new() { Name = "acme_os", FileTransferPlatform = "acme_files" };
		FileTransferRequest request = Put("image.bin") with { VerifyHash = false };
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await TestSessions.OpenAsync("linux", device.Attach(time), time);
		FileTransferPlan plan = PlanFor(request, "acme_os", descriptor, registry, null);

		// Act
		FileTransferResult result = await FileTransferService.TransferAsync(session, provider, plan, NewEnvironment(time), TestContext.Current.CancellationToken);

		// Assert
		Assert.False(result.Skipped);
		Assert.False(result.Verified);
		Assert.Equal(_content.Length, result.BytesTransferred);
		Assert.Equal(["exists:disk>image.bin", "space:disk>image.bin"], acme.Calls);
		(string RemotePath, byte[] Content) upload = Assert.Single(provider.Uploads);
		Assert.Equal("disk>image.bin", upload.RemotePath);
		Assert.Equal(_content, upload.Content);
		Assert.Empty(device.Commands);
	}
}
