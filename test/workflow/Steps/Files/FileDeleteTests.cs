// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Tests of <c>Files/Delete</c>. A repeat succeeds, a link is removed without its target, and a root itself or a folder that holds a read-only root is
/// never deleted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileDeleteTests
{
	[Fact]
	public async Task Delete_AFile_AndARepeatDeletesNothing()
	{
		using FilesStepsHost host = new();
		string path = FilesStepsHost.Put(host.Root, "a.txt");

		Assert.True((await host.DeleteAsync(path).ConfigureAwait(true)).Deleted);
		Assert.False((await host.DeleteAsync(path).ConfigureAwait(true)).Deleted);
		Assert.False(File.Exists(path));
	}

	[Fact]
	public async Task Delete_WhatIsMissing_FailsWhenThatIsNotIgnored()
	{
		using FilesStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(Path.Join(host.Root, "a.txt"), ignoreMissing: false)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Delete_AFolderWithContent_NeedsRecursive()
	{
		using FilesStepsHost host = new();
		string folder = Path.Join(host.Root, "folder");
		string inner = FilesStepsHost.Put(folder, "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(folder)).ConfigureAwait(true);
		Assert.True(File.Exists(inner));

		Assert.True((await host.DeleteAsync(folder, recursive: true).ConfigureAwait(true)).Deleted);
		Assert.False(Directory.Exists(folder));
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("", true)]
	[InlineData("/", true)]
	[InlineData("/sub/..", true)]
	public async Task Delete_ARootItself_Fails(string suffix, bool recursive)
	{
		using FilesStepsHost host = new();
		string inner = FilesStepsHost.Put(host.Root, Path.Join("sub", "a.txt"));

		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(host.Root + suffix, recursive)).ConfigureAwait(true);

		Assert.True(File.Exists(inner));
	}

	// An allowed root inside another one is a root too
	[Fact]
	public async Task Delete_ANestedRoot_Fails()
	{
		string nested = string.Empty;
		using FilesStepsHost host = new(options =>
		{
			nested = Path.Join(options.AllowedRoots[0], "nested");
			options.AllowedRoots.Add(nested);
		});
		string inner = FilesStepsHost.Put(nested, "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(nested, recursive: true)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(host.Root, recursive: true)).ConfigureAwait(true);

		Assert.True(File.Exists(inner));
	}

	[Theory]
	[InlineData("delete")]
	[InlineData("move")]
	public async Task AFolderThatHoldsAReadOnlyRoot_IsNotRemoved(string operation)
	{
		string locked = string.Empty;
		using FilesStepsHost host = new(options =>
		{
			locked = Path.Join(options.AllowedRoots[0], "folder", "locked");
			options.ReadOnlyRoots.Add(locked);
		});
		string inner = FilesStepsHost.Put(locked, "a.txt");
		string folder = Path.Join(host.Root, "folder");

		await Assert.ThrowsAsync<StepFailureException>(() => operation is "delete"
			? host.DeleteAsync(folder, recursive: true)
			: host.MoveAsync(folder, Path.Join(host.Root, "moved"))).ConfigureAwait(true);

		Assert.True(File.Exists(inner));
	}

	[Fact]
	public async Task Delete_ALinkToAFile_RemovesTheLinkOnly()
	{
		using FilesStepsHost host = new();
		string target = FilesStepsHost.Put(host.Outside, "a.txt");
		string link = FilesStepsHost.LinkFile(Path.Join(host.Root, "link"), target);

		Assert.True((await host.DeleteAsync(link).ConfigureAwait(true)).Deleted);

		Assert.False(File.Exists(link));
		Assert.True(File.Exists(target));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Delete_ALinkToAFolder_RemovesTheLinkOnly(bool recursive)
	{
		using FilesStepsHost host = new();
		string target = FilesStepsHost.Put(host.Outside, "a.txt");
		string link = FilesStepsHost.LinkFolder(Path.Join(host.Root, "link"), host.Outside);

		Assert.True((await host.DeleteAsync(link, recursive).ConfigureAwait(true)).Deleted);

		Assert.False(Directory.Exists(link));
		Assert.True(File.Exists(target));
	}

	[Fact]
	public async Task Delete_AFolderWithALinkOut_KeepsWhatTheLinkLeadsTo()
	{
		using FilesStepsHost host = new();
		string target = FilesStepsHost.Put(host.Outside, "a.txt");
		string folder = Directory.CreateDirectory(Path.Join(host.Root, "folder")).FullName;
		FilesStepsHost.LinkFolder(Path.Join(folder, "link"), host.Outside);

		await host.DeleteAsync(folder, recursive: true).ConfigureAwait(true);

		Assert.False(Directory.Exists(folder));
		Assert.True(File.Exists(target));
	}
}
