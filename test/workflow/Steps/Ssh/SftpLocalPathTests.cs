// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>
/// Tests <see cref="SftpSteps.ResolveLocalPath"/> against a real temporary directory tree. It is pure file system logic
/// that needs no SSH connection.
/// </summary>
public sealed class SftpLocalPathTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("sftp-policy-root-").FullName;
	private readonly string _outsideRoot = Directory.CreateTempSubdirectory("sftp-policy-outside-").FullName;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_NoRoots_RejectsEveryPath()
	{
		string path = Path.Combine(_root, "file.txt");

		StepFailureException exception = Assert.Throws<StepFailureException>(
			() => Resolve(path, []));

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_InsideRoot_ReturnsCanonicalPath()
	{
		string path = Path.Combine(_root, "sub", "file.txt");

		string resolved = Resolve(path, [_root]);

		Assert.Equal(Path.GetFullPath(path), resolved);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_DotDotEscape_IsRejected()
	{
		string path = Path.Combine(_root, "..", Path.GetFileName(_outsideRoot), "file.txt");

		Assert.Throws<StepFailureException>(() => Resolve(path, [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_SiblingSharingRootPrefix_IsRejected()
	{
		// A sibling directory whose name merely starts with the root's name must not pass a naive StartsWith check.
		string sibling = _root + "-sibling";
		Directory.CreateDirectory(sibling);
		try
		{
			string path = Path.Combine(sibling, "file.txt");

			Assert.Throws<StepFailureException>(() => Resolve(path, [_root]));
		}
		finally
		{
			Directory.Delete(sibling, recursive: true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_RelativePath_IsRejected()
	{
		Assert.Throws<StepFailureException>(() => Resolve("relative/file.txt", [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_FileSymlinkOutOfRoot_IsRejected()
	{
		string targetFile = Path.Combine(_outsideRoot, "secret.txt");
		File.WriteAllText(targetFile, "secret");
		string linkPath = Path.Combine(_root, "link.txt");

		if (!TryCreateFileSymbolicLink(linkPath, targetFile))
		{
			Assert.Skip("This environment does not permit creating filesystem symlinks.");
			return;
		}

		Assert.Throws<StepFailureException>(() => Resolve(linkPath, [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_DirectorySymlinkOutOfRoot_IsRejected()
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

		Assert.Throws<StepFailureException>(() => Resolve(pathThroughLink, [_root]));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_SymlinkWithinRoot_IsAllowed()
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

		string resolved = Resolve(pathThroughLink, [_root]);

		Assert.Equal(Path.GetFullPath(Path.Combine(targetDir, "file.txt")), resolved);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ResolveLocalPath_BlankRootBesideAUsableOne_IsIgnored()
	{
		string path = Path.Combine(_root, "file.txt");

		Assert.Equal(path, Resolve(path, [_root, " "]));
		Assert.Throws<StepFailureException>(() => Resolve(path, [string.Empty]));
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		TryDeleteRecursively(_root);
		TryDeleteRecursively(_outsideRoot);
		GC.SuppressFinalize(this);
	}

	private static string Resolve(string localPath, IList<string> allowedRoots)
		=> SftpSteps.ResolveLocalPath(localPath, allowedRoots, ConfinedPathIntent.Read);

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
