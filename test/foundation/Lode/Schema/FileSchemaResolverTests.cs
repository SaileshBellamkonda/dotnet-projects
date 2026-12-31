// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text;

using GoldBull.Lode.Reading;
using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests loading schemas from files.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileSchemaResolverTests
{
	/// <summary>A file below a root loads, relative to the document.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-003")]
	public async Task ValidateReferencedAsync_ShouldLoadAFileBelowARoot()
	{
		using TempFolder folder = new();
		folder.Write("orders.schema.lode", "type Config: {a: int}");

		LodeReadResult result = await LodeSchema.ValidateReferencedAsync(
			"%schema \"./orders.schema.lode#Config\"\na: 1"u8.ToArray(),
			new LodeSchemaOptions { SchemaResolver = new FileSchemaResolver([folder.Root]) },
			folder.Document,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(result.Diagnostics);
		Assert.Equal("a:1", Schemas.Compact(result.Document));
	}

	/// <summary>A relative reference needs a document with a location.</summary>
	/// <param name="source">The source of the document.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-004")]
	[InlineData(null)]
	[InlineData("request body")]
	public async Task ResolveAsync_ShouldNotFindARelativeReferenceWithoutALocation(string? source)
	{
		using TempFolder folder = new();
		folder.Write("s.lode", "type T: int");

		LodeSchemaResolveResult result = await ResolveAsync(folder.Root, "s.lode", source).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.NotFound, result.Status);
	}

	/// <summary>A path that leaves the roots is blocked, whether its file exists or not.</summary>
	/// <param name="reference">The reference; <c>{outer}</c> stands for the folder around the root.</param>
	/// <param name="target">The file that it names, relative to the folder around the root.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-005")]
	[InlineData("../outside.lode", "outside.lode")]
	[InlineData("{outer}/outside.lode", "outside.lode")]
	[InlineData("sub/../../outside.lode", "outside.lode")]
	[InlineData("../root-sibling/s.lode", "root-sibling/s.lode")]
	[InlineData("file:///etc/passwd", "outside.lode")]
	[InlineData("https://schemas.example.com/s.lode", "outside.lode")]
	public async Task ResolveAsync_ShouldBlockAPathOutsideTheRoots(string reference, string target)
	{
		ArgumentNullException.ThrowIfNull(reference);
		using TempFolder folder = new();
		string asked = reference.Replace("{outer}", folder.Outer, StringComparison.Ordinal);

		LodeSchemaResolveResult absent = await ResolveAsync(folder.Root, asked, folder.Document).ConfigureAwait(true);
		folder.Write(Path.Combine("..", target), "type T: int");
		LodeSchemaResolveResult present = await ResolveAsync(folder.Root, asked, folder.Document).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, absent.Status);
		Assert.Equal(LodeSchemaResolveStatus.Blocked, present.Status);
	}

	/// <summary>A link that leaves the roots is blocked, for a file and for a folder.</summary>
	/// <param name="link">The name of the link in the root.</param>
	/// <param name="target">What it points to.</param>
	/// <param name="reference">The reference.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-006")]
	[InlineData("file.lode", "../outside/s.lode", "file.lode")]
	[InlineData("folder", "../outside", "folder/s.lode")]
	[InlineData("gone.lode", "../outside/absent.lode", "gone.lode")]
	[InlineData("chain.lode", "hop", "chain.lode")]
	public async Task ResolveAsync_ShouldBlockALinkOutOfTheRoots(string link, string target, string reference)
	{
		using TempFolder folder = new();
		folder.Write("../outside/s.lode", "type T: int");
		File.CreateSymbolicLink(Path.Combine(folder.Root, "hop"), "../outside/s.lode");
		if (!string.Equals(link, "hop", StringComparison.Ordinal))
		{
			File.CreateSymbolicLink(Path.Combine(folder.Root, link), target);
		}

		LodeSchemaResolveResult result = await ResolveAsync(folder.Root, reference, folder.Document).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
	}

	/// <summary>A link that stays in the roots is followed, and so is a root that is a link.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-006")]
	public async Task ResolveAsync_ShouldFollowALinkWithinTheRoots()
	{
		using TempFolder folder = new();
		string file = folder.Write("sub/s.lode", "type T: int");
		File.CreateSymbolicLink(Path.Combine(folder.Root, "near.lode"), "sub/s.lode");
		string alias = Path.Combine(folder.Outer, "alias");
		Directory.CreateSymbolicLink(alias, folder.Root);

		LodeSchemaResolveResult result = await ResolveAsync(alias, "near.lode", Path.Combine(alias, "data.lode")).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Loaded, result.Status);
		Assert.Equal(file, result.Source);
		Assert.Equal("type T: int", Encoding.UTF8.GetString(result.Content.Span));
	}

	/// <summary>A link that points to itself ends.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-006")]
	public async Task ResolveAsync_ShouldEndAtALinkThatLoops()
	{
		using TempFolder folder = new();
		File.CreateSymbolicLink(Path.Combine(folder.Root, "a.lode"), "a.lode");

		LodeSchemaResolveResult result = await ResolveAsync(folder.Root, "a.lode", folder.Document).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
	}

	/// <summary>A resolver without roots blocks every reference.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-007")]
	public async Task ResolveAsync_ShouldBlockEverythingWithoutRoots()
	{
		using TempFolder folder = new();
		string file = folder.Write("s.lode", "type T: int");

		LodeSchemaResolveResult result = await new FileSchemaResolver([]).ResolveAsync(file, null, 1024, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
	}

	/// <summary>A file that is not there, and a folder, are not found.</summary>
	/// <param name="reference">The reference.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-008")]
	[InlineData("absent.lode")]
	[InlineData("sub")]
	[InlineData(".")]
	public async Task ResolveAsync_ShouldNotFindWhatIsNoFile(string reference)
	{
		using TempFolder folder = new();
		folder.Write("sub/s.lode", "type T: int");

		LodeSchemaResolveResult result = await ResolveAsync(folder.Root, reference, folder.Document).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.NotFound, result.Status);
	}

	private static async Task<LodeSchemaResolveResult> ResolveAsync(string root, string reference, string? source)
		=> await new FileSchemaResolver([root]).ResolveAsync(reference, source, 1024, TestContext.Current.CancellationToken).ConfigureAwait(true);

	/// <summary>A pipe below a root is not opened, so it holds nothing up.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-008")]
	public async Task ResolveAsync_ShouldNotWaitForAPipe()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Named pipes are not files there.");
		using TempFolder folder = new();
		using (Process make = Process.Start("mkfifo", [Path.Combine(folder.Root, "pipe.lode")]))
		{
			await make.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		LodeSchemaResolveResult result = await ResolveAsync(folder.Root, "pipe.lode", folder.Document)
			.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Empty(result.Content.ToArray());
	}

	/// <summary>A name that Windows treats as a device or a stream is told apart.</summary>
	/// <param name="reference">The reference.</param>
	/// <param name="expected">Whether it is refused there.</param>
	[Theory]
	[Trait("Case", "TC-RESOLVE-005")]
	[InlineData("con", true)]
	[InlineData("sub/NUL.lode", true)]
	[InlineData("sub\\com1 .lode", true)]
	[InlineData("LPT\u00b9.lode", true)]
	[InlineData("conin$", true)]
	[InlineData("s.lode:stream", true)]
	[InlineData("C:\\root\\s.lode:x", true)]
	[InlineData("s.lode.", true)]
	[InlineData("aux /s.lode", true)]
	[InlineData("C:\\root\\s.lode", false)]
	[InlineData("../console.lode", false)]
	[InlineData("./com10.lode", false)]
	public void IsUnsafeOnWindows_ShouldTellDevicesAndStreams(string reference, bool expected)
		=> Assert.Equal(expected, FileSchemaResolver.IsUnsafeOnWindows(reference));

	/// <summary>Paths are compared without case on Windows alone.</summary>
	/// <param name="windows">Whether the system is Windows.</param>
	/// <param name="macOS">Whether the system is macOS.</param>
	/// <param name="expected">The comparison.</param>
	[Theory]
	[Trait("Case", "TC-RESOLVE-005")]
	[InlineData(true, false, StringComparison.OrdinalIgnoreCase)]
	[InlineData(false, true, StringComparison.Ordinal)]
	[InlineData(false, false, StringComparison.Ordinal)]
	public void ComparisonFor_ShouldIgnoreCaseOnWindowsOnly(bool windows, bool macOS, StringComparison expected)
		=> Assert.Equal(expected, FileSchemaResolver.ComparisonFor(windows, macOS));
}
