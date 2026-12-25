// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// How a source reaches its inventory server: the address, the token and the limits of a listing. The options of a server source derive from it.
/// </summary>
public abstract class InventoryServerOptions
{
	// The longest wait that a timer takes, which is the limit of the reader too.
	private static readonly TimeSpan _longestDuration = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	/// <summary>Initializes a new instance of the <see cref="InventoryServerOptions"/> class.</summary>
	/// <param name="defaultName">The name of a source that is given no other one.</param>
	protected InventoryServerOptions(string defaultName) => Name = defaultName;

	/// <summary>Gets or sets the name of the source. An inventory source puts it in every device key.</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores.</value>
	public string Name { get; set; }

	/// <summary>Gets or sets the address of the server.</summary>
	/// <value>An absolute <c>https</c> address, below which the <c>api/</c> paths are read.</value>
	public Uri? BaseAddress { get; set; }

	/// <summary>Gets or sets whether an <c>http</c> address is accepted. Over <c>http</c> anyone on the path can read the token and change the addresses that the server gives for its devices.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowInsecureHttp { get; set; }

	/// <summary>Gets or sets the API token. Set this or <see cref="TokenProvider"/>, not both.</summary>
	/// <value>A token.</value>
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

	/// <summary>Gets or sets the largest size of all the responses of one collection together, in bytes.</summary>
	/// <value>128 MiB by default.</value>
	public long MaxListingBytes { get; set; } = 128L * 1024 * 1024;

	/// <summary>Gets or sets the time one request may take.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the time one listing may take.</summary>
	/// <value>5 minutes by default.</value>
	public TimeSpan ListTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Adds a message for each of these settings that is wrong.</summary>
	/// <param name="failures">What the messages are added to. Each one is fixed text that names a setting and quotes no value, because it reaches logs.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failures"/> is <see langword="null"/>.</exception>
	public void CheckServerSettings(ICollection<string> failures)
	{
		ArgumentNullException.ThrowIfNull(failures);

		CheckServer(failures);
		CheckLimits(failures);
	}

	/// <summary>Makes what an <see cref="InventoryRestReader"/> of this server is made with. The settings are expected to have passed <see cref="CheckServerSettings"/>.</summary>
	/// <param name="authorizationOf">Gives the value of the <c>Authorization</c> header for a token. It is not asked for a blank one, which gives an empty value that the reader refuses.</param>
	/// <returns>The options of the reader.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="authorizationOf"/> is <see langword="null"/>.</exception>
	public InventoryRestOptions ToRestOptions(Func<string, string> authorizationOf)
	{
		ArgumentNullException.ThrowIfNull(authorizationOf);

		return new InventoryRestOptions
		{
			BaseAddress = BaseAddress,
			AllowInsecureHttp = AllowInsecureHttp,
			AuthorizationProvider = AuthorizationProvider(authorizationOf),
			MaxResponseBytes = MaxResponseBytes,
			MaxEntries = MaxEntries,
			MaxListingBytes = MaxListingBytes,
			RequestTimeout = Timeout,
			ListTimeout = ListTimeout,
		};
	}

	private Func<CancellationToken, ValueTask<string>> AuthorizationProvider(Func<string, string> authorizationOf)
	{
		// No token gives no value, rather than a scheme with nothing after it.
		string HeaderOf(string? token) => string.IsNullOrWhiteSpace(token) ? string.Empty : authorizationOf(token);

		if (TokenProvider is { } provider)
		{
			return async cancellationToken => HeaderOf(await provider(cancellationToken).ConfigureAwait(false));
		}

		string header = HeaderOf(Token);
		return _ => new ValueTask<string>(header);
	}

	private void CheckServer(ICollection<string> failures)
	{
		// The rule of every source name, which the registry of the inventory sources holds too.
		if (!FeatureNames.IsValidName(Name))
		{
			failures.Add("Name must be 1 to 64 letters, digits, dots, hyphens or underscores.");
		}

		// The same rules as the reader, which would otherwise refuse the address at the first listing.
		if (BaseAddress is not { IsAbsoluteUri: true } address
			|| !(address.Scheme == Uri.UriSchemeHttps || (AllowInsecureHttp && address.Scheme == Uri.UriSchemeHttp))
			|| address.UserInfo.Length > 0
			|| address.Query.Length > 0
			|| address.Fragment.Length > 0)
		{
			failures.Add("BaseAddress must be an absolute https address (http only with AllowInsecureHttp) without a user name, a query or a fragment.");
		}

		if ((Token is null) == (TokenProvider is null))
		{
			failures.Add("Exactly one of Token and TokenProvider must be set.");
		}
		else if (Token is { } token && (token.Length == 0 || token.Any(static character => character is <= ' ' or > '~')))
		{
			failures.Add("Token must not be empty and must hold only printable ASCII characters without spaces.");
		}
	}

	private void CheckLimits(ICollection<string> failures)
	{
		if (PageSize < 1)
		{
			failures.Add("PageSize must be at least 1.");
		}

		if (MaxEntries < 1)
		{
			failures.Add("MaxEntries must be at least 1.");
		}

		if (MaxResponseBytes < 1)
		{
			failures.Add("MaxResponseBytes must be at least 1.");
		}

		if (MaxListingBytes < 1)
		{
			failures.Add("MaxListingBytes must be at least 1.");
		}

		if (Timeout <= TimeSpan.Zero || Timeout > _longestDuration)
		{
			failures.Add("Timeout must be more than zero and at most 49 days.");
		}

		if (ListTimeout <= TimeSpan.Zero || ListTimeout > _longestDuration)
		{
			failures.Add("ListTimeout must be more than zero and at most 49 days.");
		}
	}
}
