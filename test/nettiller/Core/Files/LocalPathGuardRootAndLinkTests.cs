// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of <see cref="LocalPathGuard"/> for a transfer root that is the root of the file system, and for chains of symbolic links, which the guard follows only up to a limit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LocalPathGuardRootAndLinkTests
{
	/// <summary>The most links one path may go through; a chain of more is refused.</summary>
	private const int LINK_LIMIT = 32;

	/// <summary>
	/// Verifies that a transfer root that is the root of the file system keeps its single separator, accepts a path below it (whether or not it exists), and still refuses the root itself.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithTheRootOfTheFileSystem_AcceptsPathsBelowItAndRefusesTheRootItself()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A root of the file system that starts with a separator is a Unix form.");
		string name = "nettiller-" + Guid.NewGuid().ToString("N");

		// Act
		string root = LocalPathGuard.CanonicalRoot("/");
		string below = LocalPathGuard.ResolveInsideRoot("/", name + "/file.bin");
		DeviceFileTransferException refused = Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot("/", "."));

		// Assert
		Assert.Equal("/", root);
		Assert.Equal("/" + name + "/file.bin", below);
		Assert.Equal("The local path is outside the file transfer root.", refused.Message);
	}

	/// <summary>
	/// Verifies that a chain of links that is not longer than the limit is followed to the real directory.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithAShortChainOfLinks_ResolvesToTheRealDirectory()
	{
		// Arrange
		using TempDirectory root = new();
		string first = BuildChain(root, links: 5);

		// Act
		string resolved = LocalPathGuard.ResolveInsideRoot(root.Path, Path.GetFileName(first));

		// Assert
		Assert.Equal(Path.Combine(root.Combine("real"), "x", "x", "x", "x"), resolved);
	}

	/// <summary>
	/// Verifies that a chain of links that is longer than the limit is refused with a fixed text instead of being followed to its end.
	/// </summary>
	[Fact]
	public void ResolveInsideRoot_WithMoreLinksInAChainThanTheLimit_IsRefused()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows resolves a whole chain of links in one call, so the guard counts one link.");
		using TempDirectory root = new();
		string first = BuildChain(root, links: LINK_LIMIT + 4);

		// Act
		DeviceFileTransferException refused = Assert.Throws<DeviceFileTransferException>(() => LocalPathGuard.ResolveInsideRoot(root.Path, Path.GetFileName(first)));

		// Assert
		Assert.Equal("The local path contains too many links.", refused.Message);
	}

	/// <summary>
	/// Builds a chain of directory links in the directory: <c>l0</c> points into <c>l1</c> and one level down, <c>l1</c> into <c>l2</c> and one level down, and the last link at the directory <c>real</c>, which holds
	/// a tree of directories named <c>x</c> that is deeper than the chain, so that every link can be followed. A path through <c>l0</c> goes through one link per element of the chain, each of them a link in the
	/// middle of the path that the target of the one before names.
	/// </summary>
	/// <param name="root">The directory.</param>
	/// <param name="links">The number of links in the chain.</param>
	/// <returns>The full path of the first link.</returns>
	private static string BuildChain(TempDirectory root, int links)
	{
		string deepest = root.Combine("real");
		for (int level = 0; level <= links; level++)
		{
			deepest = Path.Combine(deepest, "x");
		}

		_ = Directory.CreateDirectory(deepest);
		for (int index = 0; index < links; index++)
		{
			string target = index == links - 1 ? root.Combine("real") : Path.Combine(root.Combine($"l{index + 1}"), "x");
			TempDirectory.CreateLinkOrSkip(root.Combine($"l{index}"), target, directory: true);
		}

		return root.Combine("l0");
	}
}
