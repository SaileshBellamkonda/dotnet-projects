// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// How one source of this package reaches its NetBox server: the address, the token and the limits of a listing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public abstract class NetBoxConnectionOptions
{
	/// <summary>The default value of <see cref="Name"/>.</summary>
	public const string DEFAULT_NAME = "netbox";

	/// <summary>Gets or sets the name of the source. An inventory source puts it in every device key.</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores; <see cref="DEFAULT_NAME"/> by default.</value>
	public string Name { get; set; } = DEFAULT_NAME;

	/// <summary>Gets or sets the address of the NetBox server.</summary>
	/// <value>An absolute <c>https</c> address, below which the <c>api/</c> paths are read.</value>
	public Uri? BaseAddress { get; set; }

	/// <summary>Gets or sets whether an <c>http</c> address is accepted.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowInsecureHttp { get; set; }

	/// <summary>Gets or sets the API token. Set this or <see cref="TokenProvider"/>, not both.</summary>
	/// <value>A token; one that starts with <c>nbt_</c> is sent as a bearer token.</value>
	public string? Token { get; set; }

	/// <summary>Gets or sets what gives the API token for each request, for a host that keeps it in a vault.</summary>
	/// <value>A function, or <see langword="null"/> when <see cref="Token"/> is set.</value>
	public Func<CancellationToken, ValueTask<string>>? TokenProvider { get; set; }

	/// <summary>Gets or sets how many items one request asks for.</summary>
	/// <value>500 by default.</value>
	public int PageSize { get; set; } = 500;

	/// <summary>Gets or sets the most items one collection of a listing may hold.</summary>
	/// <value>10000 by default.</value>
	public int MaxEntries { get; set; } = 10_000;

	/// <summary>Gets or sets the largest size of one response, in bytes.</summary>
	/// <value>16 MiB by default.</value>
	public int MaxResponseBytes { get; set; } = 16 * 1024 * 1024;

	/// <summary>Gets or sets the time one request may take.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the time one listing may take.</summary>
	/// <value>5 minutes by default.</value>
	public TimeSpan ListTimeout { get; set; } = TimeSpan.FromMinutes(5);

	// What answers the requests instead of the network, for the tests of a source that the container makes.
	internal HttpMessageHandler? Handler { get; set; }
}
