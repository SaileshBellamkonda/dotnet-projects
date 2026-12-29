// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>The options of the Ftp steps, named by the service key of <c>AddFtpSteps</c>.</summary>
public sealed class FtpStepOptions
{
	/// <summary>Gets the folders of the worker that an upload may read from and a download may write to.</summary>
	/// <value>Absolute paths. Empty by default, which refuses every local path.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>Gets or sets the largest file that a step uploads or downloads.</summary>
	/// <value>Bytes, 1 GiB by default.</value>
	public long MaxFileBytes { get; set; } = 1_073_741_824;

	/// <summary>Gets or sets the largest content that a request carries inline or a result returns inline.</summary>
	/// <value>Bytes, 65,536 by default. Inline content is kept in the workflow history.</value>
	public int MaxInlineBytes { get; set; } = 65_536;

	/// <summary>Gets or sets the most entries that <c>Ftp/List</c> returns.</summary>
	/// <value>1,000 by default.</value>
	public int MaxListEntries { get; set; } = 1_000;

	/// <summary>Gets or sets the most entries a step reads from the server to list a folder or to find a name in one.</summary>
	/// <value>100,000 by default.</value>
	public int MaxListVisitedEntries { get; set; } = 100_000;

	/// <summary>Gets or sets the most entries below a folder that a recursive <c>Ftp/Delete</c> removes.</summary>
	/// <value>10,000 by default. Files, links and folders all count, and they are counted before anything is deleted.</value>
	public int MaxDeleteEntries { get; set; } = 10_000;

	/// <summary>Gets or sets whether a connection may say that it uses FTP without TLS.</summary>
	/// <value>
	/// <see langword="false"/> by default: a connection with the setting <c>Tls</c> set to <c>None</c> is then refused. Without TLS the password and
	/// every file cross the network as they are.
	/// </value>
	public bool AllowPlaintext { get; set; }
}
