// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Tests <see cref="SftpLocalPathPolicy.ResolveAllowedLocalPath"/> against a real temporary directory tree —
/// pure filesystem logic that needs no live SSH connection.
/// </summary>
public sealed class SftpLocalPathPolicyTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("sftp-policy-root-").FullName;
	private readonly string _outsideRoot = Directory.CreateTempSubdirectory("sftp-policy-outside-").FullName;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_NoRoots_RejectsEveryPath()
	{
		string path = Path.Combine(_root, "file.txt");

		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SftpLocalPathPolicy.ResolveAllowedLocalPath(path, []));

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_InsideRoot_ReturnsCanonicalPath()
	{
		string path = Path.Combine(_root, "sub", "file.txt");

		string resolved = SftpLocalPathPolicy.ResolveAllowedLocalPath(path, [_root]);

		Assert.Equal(Path.GetFullPath(path), resolved);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_DotDotEscape_IsRejected()
	{
		string path = Path.Combine(_root, "..", Path.GetFileName(_outsideRoot), "file.txt");

		Assert.Throws<DurableTaskFailureException>(() => SftpLocalPathPolicy.ResolveAllowedLocalPath(path, [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_SiblingSharingRootPrefix_IsRejected()
	{
		// A sibling directory whose name merely starts with the root's name must not pass a naive StartsWith check.
		string sibling = _root + "-sibling";
		Directory.CreateDirectory(sibling);
		try
		{
			string path = Path.Combine(sibling, "file.txt");

			Assert.Throws<DurableTaskFailureException>(() => SftpLocalPathPolicy.ResolveAllowedLocalPath(path, [_root]));
		}
		finally
		{
			Directory.Delete(sibling, recursive: true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_RelativePath_IsRejected()
	{
		Assert.Throws<DurableTaskFailureException>(() => SftpLocalPathPolicy.ResolveAllowedLocalPath("relative/file.txt", [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_FileSymlinkOutOfRoot_IsRejected()
	{
		string targetFile = Path.Combine(_outsideRoot, "secret.txt");
		File.WriteAllText(targetFile, "secret");
		string linkPath = Path.Combine(_root, "link.txt");

		if (!TryCreateFileSymbolicLink(linkPath, targetFile))
		{
			Assert.Skip("This environment does not permit creating filesystem symlinks.");
			return;
		}

		Assert.Throws<DurableTaskFailureException>(() => SftpLocalPathPolicy.ResolveAllowedLocalPath(linkPath, [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_DirectorySymlinkOutOfRoot_IsRejected()
	{
		string targetDir = Path.Combine(_outsideRoot, "target-dir");
		Directory.CreateDirectory(targetDir);
		File.WriteAllText(Path.Combine(targetDir, "file.txt"), "secret");
		string linkDir = Path.Combine(_root, "link-dir");

		if (!TryCreateDirectorySymbolicLink(linkDir, targetDir))
		{
			Assert.Skip("This environment does not permit creating filesystem symlinks.");
			return;
		}

		string pathThroughLink = Path.Combine(linkDir, "file.txt");

		Assert.Throws<DurableTaskFailureException>(() => SftpLocalPathPolicy.ResolveAllowedLocalPath(pathThroughLink, [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveAllowedLocalPath_SymlinkWithinRoot_IsAllowed()
	{
		string targetDir = Path.Combine(_root, "real");
		Directory.CreateDirectory(targetDir);
		File.WriteAllText(Path.Combine(targetDir, "file.txt"), "content");
		string linkDir = Path.Combine(_root, "alias");

		if (!TryCreateDirectorySymbolicLink(linkDir, targetDir))
		{
			Assert.Skip("This environment does not permit creating filesystem symlinks.");
			return;
		}

		string pathThroughLink = Path.Combine(linkDir, "file.txt");

		string resolved = SftpLocalPathPolicy.ResolveAllowedLocalPath(pathThroughLink, [_root]);

		Assert.Equal(Path.GetFullPath(Path.Combine(targetDir, "file.txt")), resolved);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		TryDeleteRecursively(_root);
		TryDeleteRecursively(_outsideRoot);
		GC.SuppressFinalize(this);
	}

	private static void TryDeleteRecursively(string path)
	{
		try
		{
			Directory.Delete(path, recursive: true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	private static bool TryCreateFileSymbolicLink(string linkPath, string targetPath)
	{
		try
		{
			File.CreateSymbolicLink(linkPath, targetPath);
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static bool TryCreateDirectorySymbolicLink(string linkPath, string targetPath)
	{
		try
		{
			Directory.CreateSymbolicLink(linkPath, targetPath);
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}
}
