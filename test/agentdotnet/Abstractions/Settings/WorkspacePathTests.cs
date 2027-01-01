// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Settings;

/// <summary>
/// Tests for <see cref="WorkspacePath"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkspacePathTests : IDisposable
{
	private readonly string _temp;
	private readonly string _root;
	private readonly string _outside;

	/// <summary>
	/// Initializes a new instance of the <see cref="WorkspacePathTests"/> class with a workspace and a folder beside it.
	/// </summary>
	public WorkspacePathTests()
	{
		string created = Directory.CreateTempSubdirectory("agentdotnet-").FullName;
		_temp = WorkspacePath.Resolve(created, created);
		_root = Path.Combine(_temp, "ws");
		_outside = Path.Combine(_temp, "ws-other");
		Directory.CreateDirectory(Path.Combine(_root, "src"));
		Directory.CreateDirectory(Path.Combine(_outside, "deep"));
	}

	/// <inheritdoc/>
	public void Dispose() => Directory.Delete(_temp, recursive: true);

	[Fact]
	public void Resolve_RelativePath_UsesTheBasePath()
	{
		string path = WorkspacePath.Resolve(Path.Combine("src", ".", "a.cs"), _root);

		Assert.Equal(Path.Combine(_root, "src", "a.cs"), path);
	}

	[Fact]
	public void Resolve_ParentSegments_AreApplied()
	{
		string path = WorkspacePath.Resolve(Path.Combine("src", "..", "..", "ws-other"), _root);

		Assert.Equal(_outside, path);
	}

	[Fact]
	public void Resolve_MissingPath_IsKept()
	{
		string path = WorkspacePath.Resolve(Path.Combine("new", "folder", "a.cs"), _root);

		Assert.Equal(Path.Combine(_root, "new", "folder", "a.cs"), path);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void Resolve_BlankPath_Throws(string path) => Assert.Throws<ArgumentException>(() => WorkspacePath.Resolve(path, _root));

	[Fact]
	public void Resolve_RelativeBasePath_Throws() => Assert.Throws<ArgumentException>(() => WorkspacePath.Resolve("a.cs", "src"));

	[Fact]
	public void TryResolveWithin_PathInside_ReturnsTheFullPath()
	{
		bool within = WorkspacePath.TryResolveWithin(_root, Path.Combine("src", "a.cs"), out string? fullPath);

		Assert.True(within);
		Assert.Equal(Path.Combine(_root, "src", "a.cs"), fullPath);
	}

	[Fact]
	public void TryResolveWithin_RootItself_IsInside() => Assert.True(WorkspacePath.TryResolveWithin(_root + Path.DirectorySeparatorChar, ".", out _));

	[Fact]
	public void TryResolveWithin_SiblingWithTheSamePrefix_IsOutside()
	{
		bool within = WorkspacePath.TryResolveWithin(_root, _outside, out string? fullPath);

		Assert.False(within);
		Assert.Null(fullPath);
	}

	[Fact]
	public void TryResolveWithin_OtherCasing_FollowsThePlatform()
	{
		string upper = Path.Combine(_temp, "WS", "src");

		bool within = WorkspacePath.TryResolveWithin(_root, upper, out _);

		Assert.Equal(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), within);
	}

	[Fact]
	public void TryResolveWithin_LinkThatLeavesTheRoot_IsOutside()
	{
		CreateDirectoryLink(Path.Combine(_root, "link"), _outside);

		Assert.False(WorkspacePath.TryResolveWithin(_root, Path.Combine("link", "a.cs"), out _));
	}

	[Fact]
	public void Resolve_RelativeLink_IsResolvedAgainstItsFolder()
	{
		CreateDirectoryLink(Path.Combine(_root, "src", "link"), Path.Combine("..", "..", "ws-other"));

		string path = WorkspacePath.Resolve(Path.Combine("src", "link", "a.cs"), _root);

		Assert.Equal(Path.Combine(_outside, "a.cs"), path);
	}

	[Fact]
	public void Resolve_ParentSegmentAfterLink_StartsAtTheLinkTarget()
	{
		CreateDirectoryLink(Path.Combine(_root, "link"), Path.Combine(_outside, "deep"));

		string path = WorkspacePath.Resolve(Path.Combine("link", "..", "a.cs"), _root);

		Assert.Equal(Path.Combine(_outside, "a.cs"), path);
	}

	[Fact]
	public void Resolve_LinkCycle_Throws()
	{
		CreateDirectoryLink(Path.Combine(_root, "first"), Path.Combine(_root, "second"));
		CreateDirectoryLink(Path.Combine(_root, "second"), Path.Combine(_root, "first"));

		Assert.Throws<IOException>(() => WorkspacePath.Resolve("first", _root));
	}

	private static void CreateDirectoryLink(string path, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(path, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}
	}
}
