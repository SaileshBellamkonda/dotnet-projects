// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// An HTTP API that the user interface calls on behalf of the signed-in user: its name, where the server finds it and
/// what a token for it has to carry.
/// </summary>
/// <remarks>
/// <para>
/// Every API has its own registration, so that each one receives a token meant for it. The name identifies the API in
/// the application: it names its HTTP client, and a host that forwards browser calls puts it into the path.
/// </para>
/// </remarks>
public sealed record UiDownstreamApi
{
	/// <summary>
	/// Describes a downstream API.
	/// </summary>
	/// <param name="name">The name of the API: ASCII letters, digits, hyphens and underscores.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or holds another character.</exception>
	public UiDownstreamApi(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (!name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
		{
			throw new ArgumentException("The name of an API may hold only ASCII letters, digits, hyphens and underscores.", nameof(name));
		}

		Name = name;
	}

	/// <summary>
	/// Gets the name of the API.
	/// </summary>
	/// <value>A non-empty <see langword="string"/> that is safe to use as one segment of a path.</value>
	public string Name { get; }

	/// <summary>
	/// Gets the base address of the API as the server reaches it.
	/// </summary>
	/// <value>
	/// An absolute <c>http</c> or <c>https</c> address without query or fragment, or <see langword="null"/> where it is
	/// not known, as in a browser that calls the API through its host.
	/// </value>
	/// <exception cref="ArgumentException">The assigned address is relative, has another scheme, or has a query or a fragment.</exception>
	public Uri? ServerBaseAddress
	{
		get;
		init
		{
			if (value is not null
				&& !(value.IsAbsoluteUri
					&& (value.Scheme == Uri.UriSchemeHttp || value.Scheme == Uri.UriSchemeHttps)
					&& value.Query.Length == 0
					&& value.Fragment.Length == 0))
			{
				throw new ArgumentException("The base address of an API must be an absolute http or https address without query or fragment.", nameof(value));
			}

			field = value;
		}
	}

	/// <summary>
	/// Gets the scopes that a token for this API has to carry.
	/// </summary>
	/// <value>The scope names; empty by default.</value>
	public IReadOnlyList<string> Scopes { get; init; } = [];

	/// <summary>
	/// Gets the resource that a token for this API has to be issued for.
	/// </summary>
	/// <value>The resource indicator or audience, or <see langword="null"/> when the identity provider needs none.</value>
	public string? Resource { get; init; }
}
