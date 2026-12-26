// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>What a request of <see cref="ISshAccountForwarding"/> asks for.</summary>
/// <remarks>Specification: RFC 4254 section 6.3; RFC 9987 section 7.</remarks>
public sealed record SshAccountForwardingRequest
{
	/// <summary>Gets what the listener factory is given, which is also what the policies are asked about.</summary>
	/// <value>The binding.</value>
	public required SshForwardingEndpoint Binding { get; init; }

	/// <summary>Gets the type of the channel opened to the client for a connection.</summary>
	/// <value>The channel type.</value>
	public required string ChannelType { get; init; }

	/// <summary>Gets a value that says whether the endpoint takes one connection only.</summary>
	/// <value><see langword="true"/> for one connection.</value>
	public bool SingleConnection { get; init; }

	/// <summary>Gets the most connections of the endpoint that are carried at once.</summary>
	/// <value>A count; the limit of the server on forwarding channels holds as well.</value>
	public int MaximumChannels { get; init; } = int.MaxValue;

	/// <summary>Gets what gives the variables of the programs of the session, from the binding that was listened on.</summary>
	/// <value>A function of the binding.</value>
	public required Func<SshForwardingEndpoint, IReadOnlyDictionary<string, string>> Variables { get; init; }

	/// <summary>Gets what gives the data of a channel open, from the originator of a connection.</summary>
	/// <value>A function of the originator, which is <see langword="null"/> for a connection without a network address.</value>
	public required Func<SshForwardingEndpoint?, byte[]> OpenData { get; init; }
}
