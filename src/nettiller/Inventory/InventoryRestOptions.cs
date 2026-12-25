// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The settings of an <see cref="InventoryRestReader"/>: the server, the credential and the limits of one listing.
/// </summary>
public sealed class InventoryRestOptions
{
	/// <summary>Gets or sets the address that every path of a listing is relative to.</summary>
	/// <value>An absolute <c>https</c> address, which may have a path, or <c>http</c> when <see cref="AllowInsecureHttp"/> is set. It is required.</value>
	public Uri? BaseAddress { get; set; }

	/// <summary>Gets or sets whether an <c>http</c> base address is accepted, which lets anyone on the path read the credential and change the answers.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowInsecureHttp { get; set; }

	/// <summary>Gets or sets what gives the value of the <c>Authorization</c> header, scheme included.</summary>
	/// <value>It is required. It is asked for the value of every request.</value>
	public Func<CancellationToken, ValueTask<string>>? AuthorizationProvider { get; set; }

	/// <summary>Gets or sets the largest body of one answer.</summary>
	/// <value>16 MiB by default. The bytes are counted while they are read.</value>
	public int MaxResponseBytes { get; set; } = 16 * 1024 * 1024;

	/// <summary>Gets or sets the largest number of items of one listing.</summary>
	/// <value>10000 by default.</value>
	public int MaxEntries { get; set; } = 10_000;

	/// <summary>Gets or sets the largest size of all the answers of one collection together.</summary>
	/// <value>128 MiB by default. It bounds the memory of the items that are kept, which the two other limits together do not.</value>
	public long MaxListingBytes { get; set; } = 128L * 1024 * 1024;

	/// <summary>Gets or sets how long one request may take, the reading of its body included.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how often one request is sent again after an answer of 429, 502, 503 or 504.</summary>
	/// <value>3 by default.</value>
	public int MaxRetries { get; set; } = 3;

	/// <summary>Gets or sets the longest wait before a request is sent again, whatever the server asks for.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how long one listing may take, every page and every wait included.</summary>
	/// <value>Five minutes by default.</value>
	public TimeSpan ListTimeout { get; set; } = TimeSpan.FromMinutes(5);
}
