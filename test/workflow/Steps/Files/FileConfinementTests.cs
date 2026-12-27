// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Which paths the single file steps may use. A path outside the roots is refused before anything happens, also when it gets there by <c>..</c> or a
/// link, and a read-only root is never changed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileConfinementTests
{
	[Theory]
	[MemberData(nameof(Refused))]
	public async Task APathOutsideTheRoots_IsRefused(string operation, string route)
	{
		using FileStepsHost host = new();
		string outsideFile = FileStepsHost.Put(host.Outside, "secret.txt");
		string target = operation is "list" ? host.Outside : outsideFile;
		string path = route switch
		{
			"outside" => target,
			"traversal" => Path.Join(host.Root, "..", Path.GetRelativePath(Path.GetDirectoryName(host.Root)!, target)),
			"relative" => Path.Join("outside", "secret.txt"),
			_ => Path.Join(FileStepsHost.LinkFolder(Path.Join(host.Root, "link"), host.Outside), operation is "list" ? "." : "secret.txt"),
		};
		string own = FileStepsHost.Put(host.Root, "own.txt", "own");
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(host, operation, path, own)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
		Assert.Equal("content", await FileStepsHost.TextAsync(outsideFile).ConfigureAwait(true));
		Assert.Equal("own", await FileStepsHost.TextAsync(own).ConfigureAwait(true));
	}

	[Theory]
	[MemberData(nameof(Operations))]
	public async Task WithoutAnyRoot_EveryPathIsRefused(string operation)
	{
		using FileStepsHost host = new(options =>
		{
			options.AllowedRoots.Clear();
			options.ReadOnlyRoots.Clear();
		});
		string file = FileStepsHost.Put(host.Root, "a.txt");
		string path = operation is "list" ? host.Root : file;

		await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(host, operation, path, file)).ConfigureAwait(true);

		Assert.Equal("content", await FileStepsHost.TextAsync(file).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("write")]
	[InlineData("copyTo")]
	[InlineData("moveFrom")]
	[InlineData("moveTo")]
	[InlineData("delete")]
	public async Task AReadOnlyRoot_IsNotChanged(string operation)
	{
		using FileStepsHost host = new();
		string locked = FileStepsHost.Put(host.ReadOnly, "locked.txt", "locked");
		string own = FileStepsHost.Put(host.Root, "own.txt", "own");
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(host, operation, locked, own)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
		Assert.Equal("locked", await FileStepsHost.TextAsync(locked).ConfigureAwait(true));
		Assert.Equal("own", await FileStepsHost.TextAsync(own).ConfigureAwait(true));
	}

	[Fact]
	public async Task AReadOnlyRoot_CanBeReadListedHashedAndCopiedFrom()
	{
		using FileStepsHost host = new();
		string locked = FileStepsHost.Put(host.ReadOnly, "locked.txt", "locked");

		Assert.Equal("locked", (await host.ReadAsync(locked).ConfigureAwait(true)).Content);
		Assert.Single((await host.ListAsync(host.ReadOnly).ConfigureAwait(true)).Entries);
		Assert.Equal(6, (await host.HashAsync(locked).ConfigureAwait(true)).ByteCount);
		await host.CopyAsync(locked, Path.Join(host.Root, "copy.txt")).ConfigureAwait(true);

		Assert.Equal("locked", await FileStepsHost.TextAsync(Path.Join(host.Root, "copy.txt")).ConfigureAwait(true));
	}

	public static TheoryData<string> Operations() => new(_operations);

	public static TheoryData<string, string> Refused()
	{
		TheoryData<string, string> cases = [];
		foreach (string operation in _operations)
		{
			foreach (string route in new[] { "outside", "traversal", "relative", "link" })
			{
				cases.Add(operation, route);
			}
		}

		return cases;
	}

	private static readonly string[] _operations = ["read", "write", "copyFrom", "copyTo", "moveFrom", "moveTo", "delete", "list", "hash"];

	// The path under test is one side of the operation, and a file in the allowed root the other
	private static Task RunAsync(FileStepsHost host, string operation, string path, string own) => operation switch
	{
		"read" => host.ReadAsync(path),
		"write" => host.WriteAsync(path, "changed", overwrite: true),
		"copyFrom" => host.CopyAsync(path, Path.Join(host.Root, "new.txt")),
		"copyTo" => host.CopyAsync(own, path, overwrite: true),
		"moveFrom" => host.MoveAsync(path, Path.Join(host.Root, "new.txt")),
		"moveTo" => host.MoveAsync(own, path, overwrite: true),
		"delete" => host.DeleteAsync(path),
		"list" => host.ListAsync(path),
		_ => host.HashAsync(path),
	};
}
