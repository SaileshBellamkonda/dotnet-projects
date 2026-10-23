// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of which device types name a command set the built-in driver registry holds, and of the pure path handling of the shipped command sets.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferCommandSetTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region Lookup

	/// <summary>
	/// Verifies that the registry holds the command sets the shipped descriptors name, under the name of each.
	/// </summary>
	[Theory]
	[InlineData("linux")]
	[InlineData("cisco_ios")]
	public void TryGetFileTransferCommandSet_WithAShippedName_ReturnsTheCommandSetOfThatName(string name)
	{
		// Arrange and Act
		bool found = AllDrivers.Registry.TryGetFileTransferCommandSet(name, out FileTransferCommandSet? commandSet);

		// Assert
		Assert.True(found);
		Assert.Equal(name, commandSet!.Name);
	}

	/// <summary>
	/// Verifies that a name the registry does not hold, or no name, finds nothing (a platform without file transfer has no name).
	/// </summary>
	[Theory]
	[InlineData("cisco_nxos")]
	[InlineData("LINUX")]
	[InlineData("")]
	[InlineData(null)]
	public void TryGetFileTransferCommandSet_WithAnUnknownOrMissingName_FindsNothing(string? name)
	{
		// Arrange and Act
		bool found = AllDrivers.Registry.TryGetFileTransferCommandSet(name, out FileTransferCommandSet? commandSet);

		// Assert
		Assert.False(found);
		Assert.Null(commandSet);
	}

	/// <summary>
	/// Verifies, for every device type the built-in registry serves, that a descriptor names either no command set or one the registry holds, so a platform cannot promise a transfer it cannot run.
	/// </summary>
	[Fact]
	public void EveryBuiltInDeviceType_NamesACommandSetTheRegistryHolds_OrNone()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		List<string> unknown = [];
		foreach (string deviceType in registry.DeviceTypes)
		{
			string? name = registry.Resolve(deviceType).Platform.FileTransferPlatform;
			if (name is not null && !registry.TryGetFileTransferCommandSet(name, out _))
			{
				unknown.Add(deviceType);
			}
		}

		// Assert
		Assert.Empty(unknown);
	}

	/// <summary>
	/// Verifies which device types of the built-in registry can transfer files: the Linux family and the IOS family, over SSH and, for the descriptor, Telnet (the client refuses Telnet before the descriptor is asked).
	/// </summary>
	[Fact]
	public void TheBuiltInDeviceTypes_ThatNameACommandSet_AreTheLinuxAndIosFamilies()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		Dictionary<string, string> named = registry.DeviceTypes
			.Select(deviceType => (DeviceType: deviceType, Name: registry.Resolve(deviceType).Platform.FileTransferPlatform))
			.Where(static pair => pair.Name is not null)
			.ToDictionary(static pair => pair.DeviceType, static pair => pair.Name!, StringComparer.Ordinal);

		// Assert
		Assert.All(named.Where(static pair => pair.Value == "linux"), static pair => Assert.StartsWith("linux", pair.Key, StringComparison.Ordinal));
		Assert.All(named.Where(static pair => pair.Value == "cisco_ios"), static pair => Assert.StartsWith("cisco_", pair.Key, StringComparison.Ordinal));
		Assert.Contains("linux", named.Keys);
		Assert.Contains("cisco_ios", named.Keys);
		Assert.Contains("cisco_xe", named.Keys);
		Assert.Contains("cisco_ioswlc", named.Keys);
		Assert.DoesNotContain("cisco_nxos", named.Keys);
		Assert.DoesNotContain("generic", named.Keys);
	}

	/// <summary>
	/// Verifies that only the Linux family accepts further channels on the connection of its shell, so the IOS family asks for a connection of its own.
	/// </summary>
	[Theory]
	[InlineData("linux", true)]
	[InlineData("cisco_ios", false)]
	public void SupportsMultipleChannels_OfTheBuiltInFamilies_SaysWhetherTheFileChannelSharesTheShellConnection(string deviceType, bool shares)
	{
		// Arrange and Act
		bool supported = AllDrivers.Registry.Resolve(deviceType).Platform.SupportsMultipleChannels;

		// Assert
		Assert.Equal(shares, supported);
	}

	#endregion

	#region Linux paths

	/// <summary>
	/// Verifies how a Linux remote path is split and joined: absolute paths bypass the file system.
	/// </summary>
	[Theory]
	[InlineData("/etc/motd", "", "/etc/motd", "/etc/motd")]
	[InlineData("backup.tgz", null, "backup.tgz", "/var/tmp/backup.tgz")]
	public void LinuxSplitAndJoin_WithARemotePath_HandleAbsoluteAndRelativePaths(string remotePath, string? fileSystem, string path, string joinedOnDefault)
	{
		// Arrange
		FileTransferCommandSet platform = LinuxShell.CommandSet();

		// Act
		RemoteLocation location = platform.Split(remotePath);
		string joined = platform.Join(location.FileSystem ?? platform.DefaultFileSystem!, location.Path);

		// Assert
		Assert.Equal(new RemoteLocation(fileSystem, path), location);
		Assert.Equal(joinedOnDefault, joined);
	}

	/// <summary>
	/// Verifies that a Linux path with control characters is rejected but spaces and quotes are allowed (they are shell-quoted).
	/// </summary>
	[Theory]
	[InlineData("a\nb", false)]
	[InlineData("a\0b", false)]
	[InlineData("a\u001bb", false)]
	[InlineData("a b", true)]
	[InlineData("it's a file", true)]
	[InlineData("$(reboot)", true)]
	public void LinuxValidateRemotePath_WithText_RejectsOnlyControlCharacters(string remotePath, bool accepted)
	{
		// Arrange
		FileTransferCommandSet platform = LinuxShell.CommandSet();

		// Act
		Exception? exception = Record.Exception(() => platform.ValidateRemotePath(remotePath));

		// Assert
		Assert.Equal(accepted, exception is null);
	}

	/// <summary>
	/// Verifies that a Linux file system must be an absolute directory.
	/// </summary>
	[Fact]
	public void LinuxValidateFileSystem_WithARelativePath_Throws()
	{
		// Arrange
		FileTransferCommandSet platform = LinuxShell.CommandSet();

		// Act and Assert
		platform.ValidateFileSystem("/var/tmp");
		platform.ValidateFileSystem(string.Empty);
		Assert.Throws<DeviceFileTransferException>(() => platform.ValidateFileSystem("tmp"));
	}

	#endregion

	#region Hash algorithm

	/// <summary>
	/// Verifies the hash the Linux command set compares: SHA-256, and that it stages uploads. The IOS command set belongs to the Cisco package, whose tests pin its digest.
	/// </summary>
	[Fact]
	public void LinuxPlatform_DeclaresItsHashAlgorithmAndThatItStages()
	{
		// Arrange
		FileTransferCommandSet linux = LinuxShell.CommandSet();

		// Act and Assert
		Assert.Equal(FileHashAlgorithm.Sha256, linux.HashAlgorithm);
		Assert.True(linux.StagesUploads);
	}

	#endregion

	#region Derived command set

	/// <summary>
	/// Verifies that a command set that overrides the abstract members only keeps the documented defaults: it does not stage, and hashing may take 300 seconds.
	/// </summary>
	[Fact]
	public void ADerivedCommandSet_WithTheDefaults_DoesNotStageAndAllowsALongHash()
	{
		// Arrange
		PlainCommandSet set = new();

		// Act and Assert
		Assert.False(set.StagesUploads);
		Assert.Equal(TimeSpan.FromSeconds(300), set.HashTimeout);
	}

	/// <summary>
	/// Verifies that the staging members of a command set that does not stage refuse with a fixed message, and that so does a delete it has no command for.
	/// </summary>
	[Fact]
	public async Task ADerivedCommandSet_WithTheDefaults_RefusesStagingAndDeletion()
	{
		// Arrange
		PlainCommandSet set = new();

		// Act
		DeviceUnsupportedException path = Assert.Throws<DeviceUnsupportedException>(() => set.GetStagingPath("disk>a.bin", "t0k"));
		DeviceUnsupportedException prepare = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => set.PrepareStagingAsync(null!, "disk>a.bin", Ct));
		DeviceUnsupportedException commit = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => set.CommitStagedFileAsync(null!, "disk>a.bin", "disk>b.bin", Ct));
		DeviceUnsupportedException deleteStaged = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => set.DeleteStagedFileAsync(null!, "disk>a.bin", Ct));
		DeviceUnsupportedException delete = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => set.DeleteFileAsync(null!, "disk>a.bin", Ct));

		// Assert
		Assert.All([path, prepare, commit, deleteStaged], static exception => Assert.Equal("This platform does not stage uploads.", exception.Message));
		Assert.Equal("This platform has no command to delete a file.", delete.Message);
	}

	/// <summary>
	/// Verifies that the path check of the file channel accepts any text by default and refuses no path at all.
	/// </summary>
	[Fact]
	public void ValidateChannelPath_ByDefault_AcceptsAPathAndRefusesNull()
	{
		// Arrange
		PlainCommandSet set = new();

		// Act and Assert
		set.ValidateChannelPath("disk>a b.bin");
		_ = Assert.Throws<ArgumentNullException>(() => set.ValidateChannelPath(null!));
	}

	/// <summary>
	/// Verifies the helpers a derived command set gets: a failure is a file transfer exception with the fixed text, control characters are refused with a description, and the base name is the last segment.
	/// </summary>
	[Fact]
	public void TheProtectedHelpers_OfADerivedCommandSet_BehaveAsDocumented()
	{
		// Arrange
		DeviceFileTransferException failure = PlainCommandSet.Failure("A fixed message.");

		// Act
		DeviceFileTransferException control = Assert.Throws<DeviceFileTransferException>(() => PlainCommandSet.Reject("a\nb", "remote path"));
		PlainCommandSet.Reject("a b", "remote path");

		// Assert
		Assert.Equal("A fixed message.", failure.Message);
		Assert.Equal("The remote path contains a control character.", control.Message);
		Assert.Equal("c.bin", PlainCommandSet.LastSegment("a/b/c.bin"));
		Assert.Equal("c.bin", PlainCommandSet.LastSegment("flash:c.bin"));
		Assert.Equal("c.bin", PlainCommandSet.LastSegment("c.bin"));
		_ = Assert.Throws<ArgumentNullException>(() => PlainCommandSet.LastSegment(null!));
		_ = Assert.Throws<ArgumentNullException>(() => PlainCommandSet.Reject(null!, "remote path"));
		_ = Assert.Throws<ArgumentNullException>(() => PlainCommandSet.Reject("a", null!));
	}

	/// <summary>
	/// Verifies that the command helper of a derived command set sends one command to the session and returns what the device printed, and refuses a missing session.
	/// </summary>
	[Fact]
	public async Task RunAsync_OnAnOpenSession_ReturnsTheOutputOfTheCommand()
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new("root", "linux01", sudoPassword: null);
		shell.Outputs["show-it"] = ["printed by the device"];
		await using DeviceSession session = await TestSessions.OpenAsync("linux", shell.Attach(time), time);

		// Act
		string output = await PlainCommandSet.Run(session, "show-it", null, Ct);
		Task<string> missing = PlainCommandSet.Run(null!, "show-it", null, Ct);

		// Assert
		Assert.Contains("printed by the device", output, StringComparison.Ordinal);
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => missing);
	}

	#endregion
}
