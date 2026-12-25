// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The server that an inventory source reads from: its kind and its address, never a credential.
/// </summary>
public sealed record InventoryServerIdentity
{
	/// <summary>
	/// Initializes a new instance of the <see cref="InventoryServerIdentity"/> class.
	/// </summary>
	/// <param name="kind">The kind of server, a constant of the package of the source.</param>
	/// <param name="baseAddress">The absolute base address of the server.</param>
	/// <exception cref="ArgumentNullException"><paramref name="kind"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="kind"/> is empty or white space, or <paramref name="baseAddress"/> is not absolute; the message does not quote the address.</exception>
	/// <remarks>Only the host, the port and the path of the address are kept, so a user name, a password, a query or a fragment in it goes nowhere.</remarks>
	public InventoryServerIdentity(string kind, Uri baseAddress)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(kind);
		ArgumentNullException.ThrowIfNull(baseAddress);
		if (!baseAddress.IsAbsoluteUri)
		{
			throw new ArgumentException("The base address of a server is an absolute URI.", nameof(baseAddress));
		}

		Kind = kind;
		Address = baseAddress.GetComponents(UriComponents.HostAndPort | UriComponents.Path, UriFormat.UriEscaped).TrimEnd('/');
	}

	/// <summary>Gets the kind of server.</summary>
	/// <value>The kind, compared exactly.</value>
	public string Kind { get; }

	/// <summary>Gets the address of the server.</summary>
	/// <value>The host in lower case, the port and the path without a trailing slash, for example <c>inventory.example:443/netbox</c>.</value>
	public string Address { get; }
}
