// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests that were part of the tests of the core before the Cisco drivers moved out of it, and that read a type of the package: the visibility of the options and of the entry point of the IOS XR driver, the path handling of the IOS file-transfer command
/// set and the digest it compares.
/// </summary>
/// <remarks>
/// The types are internal to the package, so these tests belong to the test project of the package. Every expected value is a literal written here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoCoreMovedTests
{
	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	#region Visibility

	/// <summary>
	/// Verifies that the option record of the IOS XR driver stays internal: the option-based entry point keeps the record it takes to itself.
	/// </summary>
	[Fact]
	public void CommitOptions_OfTheXrDriver_AreNotVisible()
	{
		// Arrange
		Type type = typeof(CiscoXrCommitOptions);

		// Act
		bool visible = type.IsVisible;
		bool exported = type.Assembly.GetExportedTypes().Contains(type);

		// Assert
		Assert.False(visible);
		Assert.False(exported);
	}

	/// <summary>
	/// Verifies that the option-based commit entry point of the IOS XR driver stays internal, with its option record.
	/// </summary>
	[Fact]
	public void CommitAsync_OfTheXrDriverWithOptions_IsNotPublic()
	{
		// Arrange
		Type driver = typeof(CiscoXrDriver);

		// Act
		MethodInfo[] declared = [.. driver.GetMethods(DECLARED).Where(static candidate => candidate.Name == "CommitAsync" && candidate.GetParameters().Any(static parameter => parameter.ParameterType == typeof(DeviceSession)))];

		// Assert
		Assert.NotEmpty(declared);
		Assert.All(declared, static candidate => Assert.False(candidate.IsPublic || candidate.IsFamily || candidate.IsFamilyOrAssembly));
	}

	#endregion

	#region File-transfer paths

	/// <summary>
	/// Verifies how a Cisco remote path is split into a file system and a path.
	/// </summary>
	[Theory]
	[InlineData("flash:/foo.bin", "flash:", "foo.bin")]
	[InlineData("bootflash:foo.bin", "bootflash:", "foo.bin")]
	[InlineData("disk0:/dir/foo.bin", "disk0:", "dir/foo.bin")]
	[InlineData("foo.bin", null, "foo.bin")]
	public void CiscoSplit_WithARemotePath_SeparatesTheFileSystem(string remotePath, string? fileSystem, string path)
	{
		// Arrange
		CiscoIosFileTransferCommandSet platform = new();

		// Act
		RemoteLocation location = platform.Split(remotePath);

		// Assert
		Assert.Equal(new RemoteLocation(fileSystem, path), location);
	}

	/// <summary>
	/// Verifies how a Cisco file system and path are joined.
	/// </summary>
	[Theory]
	[InlineData("flash:", "foo.bin", "flash:/foo.bin")]
	[InlineData("flash:/", "/foo.bin", "flash:/foo.bin")]
	[InlineData("bootflash:", "dir/foo.bin", "bootflash:/dir/foo.bin")]
	public void CiscoJoin_WithAFileSystemAndPath_BuildsTheFullPath(string fileSystem, string path, string expected)
	{
		// Arrange
		CiscoIosFileTransferCommandSet platform = new();

		// Act
		string full = platform.Join(fileSystem, path);

		// Assert
		Assert.Equal(expected, full);
	}

	/// <summary>
	/// Verifies that Cisco remote paths that could inject CLI text are rejected before they reach a command.
	/// </summary>
	[Theory]
	[InlineData("foo.bin\nreload")]
	[InlineData("foo.bin\n")]
	[InlineData("flash:/foo.bin\n")]
	[InlineData("foo.bin\r\n")]
	[InlineData("foo.bin\rreload")]
	[InlineData("foo.bin\0")]
	[InlineData("foo bin")]
	[InlineData("foo.bin | include x")]
	[InlineData("foo.bin?")]
	[InlineData("foo;reload")]
	[InlineData("foo\u001b[2Jbar")]
	[InlineData("")]
	public void CiscoValidateRemotePath_WithUnsafeText_Throws(string remotePath)
	{
		// Arrange
		CiscoIosFileTransferCommandSet platform = new();

		// Act and Assert
		Assert.Throws<DeviceFileTransferException>(() => platform.ValidateRemotePath(remotePath));
	}

	/// <summary>
	/// Verifies that ordinary Cisco file names and file systems are accepted, and odd file system names are not.
	/// </summary>
	[Fact]
	public void CiscoValidate_WithOrdinaryNames_Accepts()
	{
		// Arrange
		CiscoIosFileTransferCommandSet platform = new();

		// Act and Assert
		platform.ValidateRemotePath("flash:/cat9k_iosxe.17.09.04a.SPA.bin");
		platform.ValidateRemotePath("running-config.backup_2024-01-01~1");
		platform.ValidateFileSystem("flash:");
		platform.ValidateFileSystem("bootflash:/images");
		Assert.Throws<DeviceFileTransferException>(() => platform.ValidateFileSystem("flash"));
		Assert.Throws<DeviceFileTransferException>(() => platform.ValidateFileSystem("flash: ; reload"));
	}

	/// <summary>
	/// Verifies that a file system name with a line break at its end is refused too: <c>$</c> without the multiline option also matches before a final
	/// <c>\n</c>, so a name like <c>flash:\n</c> would otherwise pass the check that keeps line breaks out of a <c>dir</c> command.
	/// </summary>
	[Theory]
	[InlineData("flash:\n")]
	[InlineData("bootflash:/images\n")]
	[InlineData("flash:/\n")]
	[InlineData("flash:\r\n")]
	public void CiscoValidateFileSystem_WithATrailingLineBreak_Throws(string fileSystem)
	{
		// Arrange
		CiscoIosFileTransferCommandSet platform = new();

		// Act and Assert
		Assert.Throws<DeviceFileTransferException>(() => platform.ValidateFileSystem(fileSystem));
	}

	#endregion

	#region Preparation of the ASA

	#endregion

	#region Hash algorithm

	/// <summary>
	/// Verifies the hash the IOS command set compares: MD5, the only digest <c>verify</c> prints, and that it does not stage uploads.
	/// </summary>
	[Fact]
	public void IosCommandSet_DeclaresItsHashAlgorithmAndThatItDoesNotStage()
	{
		// Arrange
		CiscoIosFileTransferCommandSet cisco = new();

		// Act and Assert
		Assert.Equal(FileHashAlgorithm.Md5, cisco.HashAlgorithm);
		Assert.False(cisco.StagesUploads);
	}

	#endregion
}
