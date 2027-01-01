// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests what a large file costs; it runs alone, since it counts the allocations of the process.
/// </summary>
[Collection("Alone")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileSizeTests
{
	/// <summary>A file above the limit is refused without being read.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-008")]
	public async Task ResolveAsync_ShouldRefuseALargeFileWithoutReadingIt()
	{
		using TempFolder folder = new();
		string path = folder.Write("large.lode", string.Empty);
		await using (FileStream file = File.OpenWrite(path))
		{
			file.SetLength(100L * 1024 * 1024);
		}

		FileSchemaResolver resolver = new([folder.Root]);
		long before = GC.GetTotalAllocatedBytes(precise: true);
		LodeSchemaResolveResult result = await resolver.ResolveAsync(path, null, 1024, TestContext.Current.CancellationToken).ConfigureAwait(true);
		long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;

		Assert.Equal(LodeSchemaResolveStatus.TooLarge, result.Status);
		Assert.InRange(allocated, 0, 1024 * 1024);
	}
}
