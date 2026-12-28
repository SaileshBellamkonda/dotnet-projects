// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The options of the Files steps, named by the service key of <c>AddFilesSteps</c>.</summary>
public sealed class FileStepOptions
{
	/// <summary>Gets the folders whose files the steps may read and change.</summary>
	/// <value>Absolute paths. With none here and none in <see cref="ReadOnlyRoots"/>, every path is refused.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>Gets the folders whose files the steps may only read.</summary>
	/// <value>Absolute paths. A read-only folder wins over an allowed one, whichever contains the other.</value>
	public IList<string> ReadOnlyRoots { get; } = [];

	/// <summary>Gets or sets the largest file that <c>Read</c> returns.</summary>
	/// <value>Bytes, 65,536 by default.</value>
	public int MaxInlineBytes { get; set; } = 65_536;

	/// <summary>Gets or sets the largest file that a step reads or writes.</summary>
	/// <value>Bytes, 1 GiB by default.</value>
	public long MaxFileBytes { get; set; } = 1_073_741_824;

	/// <summary>Gets or sets the most entries that <c>List</c> returns.</summary>
	/// <value>1,000 by default.</value>
	public int MaxListEntries { get; set; } = 1_000;

	/// <summary>Gets or sets the most entries that <c>List</c> looks at, whether or not they match its pattern.</summary>
	/// <value>100,000 by default. Files and folders both count; past it the result is truncated.</value>
	public int MaxListVisitedEntries { get; set; } = 100_000;

	/// <summary>Gets or sets the most entries of an archive that is written or extracted.</summary>
	/// <value>10,000 by default. Files and folders both count, also the folders that only a name implies.</value>
	public int MaxArchiveEntries { get; set; } = 10_000;

	/// <summary>Gets or sets the most bytes that one extraction writes.</summary>
	/// <value>Bytes of the expanded entries together, 1 GiB by default.</value>
	public long MaxExtractedBytes { get; set; } = 1_073_741_824;
}
