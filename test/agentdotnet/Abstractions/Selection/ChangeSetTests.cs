// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Tests for <see cref="ChangeSet"/> and <see cref="SelectionResult"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChangeSetTests
{
	[Fact]
	public void Constructor_Paths_AreDistinctAndSorted()
	{
		ChangeSet changes = new("/ws", ["src/b.cs", "src/a.cs", "src/b.cs"]);

		Assert.Equal("/ws", changes.WorkspaceRoot);
		Assert.Equal(["src/a.cs", "src/b.cs"], changes.ChangedPaths);
	}

	[Fact]
	public void Constructor_RenamedFile_HoldsOldAndNewPath()
	{
		ChangeSet changes = new("/ws", ["src/c.cs"], [new FileRename("src/old/a.cs", "src/new/a.cs")]);

		Assert.Equal(["src/c.cs", "src/new/a.cs", "src/old/a.cs"], changes.ChangedPaths);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void Constructor_BlankRoot_Throws(string root) => Assert.Throws<ArgumentException>(() => new ChangeSet(root, []));

	[Fact]
	public void Constructor_BlankPath_Throws() => Assert.Throws<ArgumentException>(() => new ChangeSet("/ws", [""]));

	[Fact]
	public void Constructor_RenameWithBlankPath_Throws() => Assert.Throws<ArgumentException>(() => new ChangeSet("/ws", [], [new FileRename("src/a.cs", " ")]));

	[Fact]
	public void SelectedAll_WithoutReason_IsFalse()
	{
		SelectionResult result = new() { Projects = [] };

		Assert.False(result.SelectedAll);
	}

	[Fact]
	public void SelectedAll_WithReason_IsTrue()
	{
		SelectionResult result = new()
		{
			Projects = [new SelectedProject { ProjectPath = "test/A/A.Tests.csproj", Reason = SelectionReason.BuildWideFile, Detail = "global.json changed" }],
			SelectedAllReason = "global.json changed",
		};

		Assert.True(result.SelectedAll);
	}
}
