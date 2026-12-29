// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>A server, and on it a user, as the command line names them.</summary>
/// <param name="UserName">The user; empty where none is named.</param>
/// <param name="HostName">The host.</param>
/// <param name="Port">The port.</param>
internal sealed record Destination(string UserName, string HostName, int Port)
{
	private const int DEFAULT_PORT = 22;

	/// <summary>Reads <c>[USER@]HOST[:PORT]</c>; an IPv6 address with a port is in brackets.</summary>
	/// <param name="text">The text.</param>
	/// <param name="withUser">Whether a user is part of it.</param>
	/// <param name="destination">The destination, when the text is one.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	public static bool TryParse(string text, bool withUser, [NotNullWhen(true)] out Destination? destination)
	{
		destination = null;
		int at = text.LastIndexOf('@');

		if (withUser ? at < 1 : at >= 0)
		{
			return false;
		}

		string user = at < 0 ? string.Empty : text[..at];
		string host = text[(at + 1)..];
		string? port = null;

		if (host.StartsWith('['))
		{
			int end = host.IndexOf(']', StringComparison.Ordinal);

			if (end < 0 || (end + 1 < host.Length && host[end + 1] != ':'))
			{
				return false;
			}

			port = end + 1 < host.Length ? host[(end + 2)..] : null;
			host = host[1..end];
		}
		else if (host.IndexOf(':', StringComparison.Ordinal) is int colon and >= 0 && colon == host.LastIndexOf(':'))
		{
			// Several colons are an IPv6 address without a port.
			port = host[(colon + 1)..];
			host = host[..colon];
		}

		int number = DEFAULT_PORT;

		if (host.Length == 0
			|| (port is not null && (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number is < 1 or > 65535)))
		{
			return false;
		}

		destination = new Destination(user, host, number);

		return true;
	}
}
