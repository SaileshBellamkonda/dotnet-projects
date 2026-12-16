// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Unit tests for <see cref="LocalPathGuard"/>: confinement of local transfer paths to the configured root.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LocalPathGuardTests
{
	#region Root

	/// <summary>
	/// Verifies that a null or blank root refuses every local-path transfer with a clear exception.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void ResolveInsideRoot_WithoutARoot_Refuses(string? root)
	{
		// Arrange & Act
		DeviceFileTransferException exception = Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(root, "file.bin"));

		// Assert
		Assert.Contains("no file transfer root", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a relative or missing root is rejected.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithARelativeOrMissingRoot_Throws()
	{
		// Arrange
		using TempDirectory temp = new();

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot("relative/root", "a.bin"));
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(temp.Combine("missing-root"), "a.bin"));
	}

	#endregion

	#region Accepted paths

	/// <summary>
	/// Verifies that relative paths (plain, nested, with redundant segments) resolve below the root.
	/// </summary>
	[Theory]
	[InlineData("a.bin")]
	[InlineData("sub/dir/a.bin")]
	[InlineData("./a.bin")]
	[InlineData("sub//a.bin")]
	[InlineData("does/not/exist/yet.bin")]
	public void ResolveInsideRoot_WithARelativePath_ReturnsAPathBelowTheRoot(string localPath)
	{
		// Arrange
		using TempDirectory temp = new();

		// Act
		string resolved = LocalPathGuard.ResolveInsideRoot(temp.Path, localPath);

		// Assert
		Assert.StartsWith(temp.Path + System.IO.Path.DirectorySeparatorChar, resolved, StringComparison.Ordinal);
		Assert.EndsWith(System.IO.Path.GetFileName(localPath), resolved, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an absolute path inside the root is accepted.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithAnAbsolutePathInsideTheRoot_IsAccepted()
	{
		// Arrange
		using TempDirectory temp = new();
		string inside = temp.Combine("sub", "a.bin");

		// Act
		string resolved = LocalPathGuard.ResolveInsideRoot(temp.Path, inside);

		// Assert
		Assert.Equal(inside, resolved);
	}

	/// <summary>
	/// Verifies that a root given with a trailing separator behaves like one without.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithATrailingSeparatorOnTheRoot_Works()
	{
		// Arrange
		using TempDirectory temp = new();

		// Act
		string resolved = LocalPathGuard.ResolveInsideRoot(temp.Path + System.IO.Path.DirectorySeparatorChar, "a.bin");

		// Assert
		Assert.Equal(temp.Combine("a.bin"), resolved);
	}

	#endregion

	#region Rejected paths

	/// <summary>
	/// Verifies that traversal, UNC, null-byte, and empty paths are rejected.
	/// </summary>
	[Theory]
	[InlineData("../outside.bin")]
	[InlineData("sub/../../outside.bin")]
	[InlineData("sub/..")]
	[InlineData("..\\outside.bin")]
	[InlineData("a\0b.bin")]
	[InlineData("\\\\server\\share\\a.bin")]
	[InlineData("//server/share/a.bin")]
	[InlineData("")]
	[InlineData("   ")]
	public void ResolveInsideRoot_WithAnUnsafePath_Throws(string localPath)
	{
		// Arrange
		using TempDirectory temp = new();

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(temp.Path, localPath));
	}

	/// <summary>
	/// Verifies that an absolute path outside the root is rejected, and that a sibling whose name starts with the root's name is not "inside" it.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithAnAbsolutePathOutsideTheRoot_Throws()
	{
		// Arrange
		using TempDirectory temp = new();
		string root = temp.Combine("root");
		Directory.CreateDirectory(root);
		Directory.CreateDirectory(temp.Combine("root-evil"));

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(root, temp.Combine("root-evil", "a.bin")));
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(root, System.IO.Path.GetTempPath() + "elsewhere.bin"));
	}

	/// <summary>
	/// Verifies that the root itself is not a valid file path.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithTheRootItself_Throws()
	{
		// Arrange
		using TempDirectory temp = new();

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(temp.Path, temp.Path));
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(temp.Path, "."));
	}

	/// <summary>
	/// Verifies that the failure messages do not echo the offending path.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithAnUnsafePath_DoesNotEchoThePathInTheMessage()
	{
		// Arrange
		using TempDirectory temp = new();
		string path = "../top-secret-name.bin";

		// Act
		DeviceFileTransferException exception = Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(temp.Path, path));

		// Assert
		Assert.DoesNotContain("top-secret-name", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(temp.Path, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the Windows-only forms: drive-relative, root-relative, and alternate data stream paths.
	/// </summary>
	[Theory]
	[InlineData("C:relative.bin")]
	[InlineData("\\rooted.bin")]
	[InlineData("a.bin:stream")]
	public void ResolveInsideRoot_WithWindowsSpecificForms_Throws(string localPath)
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsWindows(), "These forms are only special on Windows.");
		using TempDirectory temp = new();

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(temp.Path, localPath));
	}

	/// <summary>
	/// Verifies the colon rule of Windows paths: the only colon allowed is the one after the drive letter of a fully qualified path.
	/// </summary>
	[Theory]
	[InlineData(@"C:\root\a.bin", true, false)]
	[InlineData(@"sub\a.bin", false, false)]
	[InlineData(@"C:\root\a:b", true, true)]
	[InlineData(@"C:\root\file:stream", true, true)]
	[InlineData("a.bin:stream", false, true)]
	[InlineData("C:relative.bin", false, true)]
	public void HasDisallowedColon_AllowsOnlyTheDriveColon(string localPath, bool fullyQualified, bool expected)
	{
		// Arrange & Act
		bool refused = LocalPathGuard.HasDisallowedColon(localPath, fullyQualified);

		// Assert
		Assert.Equal(expected, refused);
	}

	/// <summary>
	/// Verifies that a Windows reserved device name is found in any segment, with or without an extension, a trailing dot or a trailing space, and that a name that only starts like one is not.
	/// </summary>
	[Theory]
	[InlineData(@"C:\root\NUL", true)]
	[InlineData(@"C:\root\sub\con.txt", true)]
	[InlineData("COM1", true)]
	[InlineData("com9.log", true)]
	[InlineData("LPT1", true)]
	[InlineData("sub/prn/a.bin", true)]
	[InlineData("AUX ", true)]
	[InlineData("nul.", true)]
	[InlineData("con .txt", true)]
	[InlineData("console.txt", false)]
	[InlineData("COM0", true)]
	[InlineData("lpt0.txt", true)]
	[InlineData("COM\u00b9", true)]
	[InlineData("com\u00b2.log", true)]
	[InlineData("COM\u00b3", true)]
	[InlineData("LPT\u00b9", true)]
	[InlineData("sub/lpt\u00b2/a.bin", true)]
	[InlineData("LPT\u00b3 ", true)]
	[InlineData("CONIN$", true)]
	[InlineData("conout$.txt", true)]
	[InlineData("COM\u2074", false)]
	[InlineData("CONIN", false)]
	[InlineData("COM10", false)]
	[InlineData("sub/nullable.bin", false)]
	[InlineData(@"C:\root\a.con", false)]
	public void HasReservedDeviceName_FindsDeviceNamesInAnySegment(string localPath, bool expected)
	{
		// Arrange & Act
		bool found = LocalPathGuard.HasReservedDeviceName(localPath);

		// Assert
		Assert.Equal(expected, found);
	}

	#endregion

	#region Links

	/// <summary>
	/// Verifies that a symbolic link to a file outside the root cannot be used to read it.
	/// </summary>
	[Fact]
	public void ResolveSourceFile_WithASymlinkToAFileOutsideTheRoot_Throws()
	{
		// Arrange
		using TempDirectory temp = new();
		string root = temp.Combine("root");
		Directory.CreateDirectory(root);
		string outside = temp.WriteFile("outside/secret.bin", [1, 2, 3]);
		TempDirectory.CreateLinkOrSkip(System.IO.Path.Combine(root, "link.bin"), outside, directory: false);

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveSourceFile(root, "link.bin"));
	}

	/// <summary>
	/// Verifies that a symbolic link to a directory outside the root cannot be used to reach files beyond it, for reads and writes.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithASymlinkToADirectoryOutsideTheRoot_Throws()
	{
		// Arrange
		using TempDirectory temp = new();
		string root = temp.Combine("root");
		Directory.CreateDirectory(root);
		temp.WriteFile("outside/secret.bin", [1, 2, 3]);
		TempDirectory.CreateLinkOrSkip(System.IO.Path.Combine(root, "escape"), temp.Combine("outside"), directory: true);

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveSourceFile(root, "escape/secret.bin"));
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveDestinationFile(root, "escape/new.bin"));
	}

	/// <summary>
	/// Verifies that a symbolic link that stays inside the root is followed and resolves to its real location.
	/// </summary>
	[Fact]
	public void ResolveSourceFile_WithASymlinkInsideTheRoot_ResolvesToTheTarget()
	{
		// Arrange
		using TempDirectory temp = new();
		string real = temp.WriteFile("root/real/data.bin", [9]);
		TempDirectory.CreateLinkOrSkip(temp.Combine("root", "alias.bin"), real, directory: false);

		// Act
		string resolved = LocalPathGuard.ResolveSourceFile(temp.Combine("root"), "alias.bin");

		// Assert
		Assert.Equal(System.IO.Path.GetFullPath(real), resolved);
	}

	/// <summary>
	/// Verifies that a root that is itself a symbolic link is canonicalized, so its target is the real boundary.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithARootThatIsASymlink_UsesTheRealDirectoryAsTheBoundary()
	{
		// Arrange
		using TempDirectory temp = new();
		string real = temp.Combine("real-root");
		Directory.CreateDirectory(real);
		string alias = temp.Combine("alias-root");
		TempDirectory.CreateLinkOrSkip(alias, real, directory: true);

		// Act
		string resolved = LocalPathGuard.ResolveInsideRoot(alias, "a.bin");

		// Assert
		Assert.Equal(System.IO.Path.Combine(real, "a.bin"), resolved);
	}

	/// <summary>
	/// Verifies that a dangling symbolic link is rejected rather than treated as a new file.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithADanglingSymlink_Throws()
	{
		// Arrange
		using TempDirectory temp = new();
		string root = temp.Combine("root");
		Directory.CreateDirectory(root);
		TempDirectory.CreateLinkOrSkip(System.IO.Path.Combine(root, "dangling.bin"), temp.Combine("nowhere.bin"), directory: false);

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveSourceFile(root, "dangling.bin"));
	}

	#endregion

	#region Source and destination files

	/// <summary>
	/// Verifies that a source must be an existing regular file.
	/// </summary>
	[Fact]
	public void ResolveSourceFile_WithMissingFileOrDirectory_Throws()
	{
		// Arrange
		using TempDirectory temp = new();
		Directory.CreateDirectory(temp.Combine("sub"));

		// Act & Assert
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveSourceFile(temp.Path, "missing.bin"));
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveSourceFile(temp.Path, "sub"));
	}

	/// <summary>
	/// Verifies that a destination reports whether the file exists, and needs an existing directory.
	/// </summary>
	[Fact]
	public void ResolveDestinationFile_ReportsExistenceAndRequiresTheDirectory()
	{
		// Arrange
		using TempDirectory temp = new();
		temp.WriteFile("have.bin", [1]);
		Directory.CreateDirectory(temp.Combine("dir"));

		// Act
		LocalFileTarget existing = LocalPathGuard.ResolveDestinationFile(temp.Path, "have.bin");
		LocalFileTarget fresh = LocalPathGuard.ResolveDestinationFile(temp.Path, "new.bin");

		// Assert
		Assert.True(existing.Exists);
		Assert.False(fresh.Exists);
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveDestinationFile(temp.Path, "missing-dir/new.bin"));
		Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveDestinationFile(temp.Path, "dir"));
	}

	#endregion
}
