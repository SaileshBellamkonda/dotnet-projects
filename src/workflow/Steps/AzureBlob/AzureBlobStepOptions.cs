// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The options of the AzureBlob steps, named by the service key of <c>AddAzureBlobSteps</c>.</summary>
public sealed class AzureBlobStepOptions
{
	/// <summary>Gets the destinations that a step may use.</summary>
	/// <value>
	/// Entries of the form <c>{container}/{keyPrefix}</c>; an entry ending in <c>*</c> matches by prefix. Empty by default, which refuses every
	/// destination.
	/// </value>
	public IList<string> AllowedDestinations { get; } = [];

	/// <summary>Gets the folders of the worker that a put may read from and a get may write to.</summary>
	/// <value>Absolute paths. Empty by default, which refuses every local path.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>Gets or sets the largest content that a request carries inline or a result returns inline.</summary>
	/// <value>Bytes, 65,536 by default. Inline content is kept in the workflow history.</value>
	public int MaxInlineBytes { get; set; } = 65_536;

	/// <summary>Gets or sets the largest file that a step uploads or downloads.</summary>
	/// <value>Bytes, 1 GiB by default.</value>
	public long MaxFileBytes { get; set; } = 1_073_741_824;

	/// <summary>Gets or sets the most entries that <c>AzureBlob/List</c> returns.</summary>
	/// <value>1,000 by default, the most the store is asked for in one call.</value>
	public int MaxListEntries { get; set; } = 1_000;

	/// <summary>Gets or sets how long a signed link works when the request does not say.</summary>
	/// <value>15 minutes by default.</value>
	public TimeSpan DefaultLinkLifetime { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Gets or sets the longest a signed link may work.</summary>
	/// <value>1 hour by default, at most 7 days.</value>
	public TimeSpan MaxLinkLifetime { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets whether a step may sign links that write a blob.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowWriteLinks { get; set; }

	/// <summary>Gets or sets whether a connection may name a store that is reached without TLS.</summary>
	/// <value>
	/// <see langword="false"/> by default: a connection that reaches its account with <c>http</c> is then refused. Without TLS every blob
	/// crosses the network as it is. The unkeyed options also decide this for the connection tester.
	/// </value>
	public bool AllowPlaintext { get; set; }
}
