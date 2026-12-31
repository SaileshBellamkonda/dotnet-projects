// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Lode.Schema;

/// <summary>
/// The policy of an <see cref="HttpSchemaResolver"/>.
/// </summary>
public sealed class HttpSchemaResolverOptions
{
	/// <summary>Gets the hosts that may be asked.</summary>
	/// <value>
	/// Host names and IP addresses; empty by default, which allows nothing. A loopback, private or link-local address is
	/// connected only when the list holds the address itself.
	/// </value>
	public IList<string> AllowedHosts { get; } = [];

	/// <summary>Gets a value indicating whether a loopback address may be asked over plain <c>http</c>.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool AllowLoopbackHttp { get; init; }

	/// <summary>Gets what looks host names up.</summary>
	/// <value>The default is <see langword="null"/>, for the name service of the system.</value>
	public Func<string, CancellationToken, ValueTask<IPAddress[]>>? ResolveHost { get; init; }
}
