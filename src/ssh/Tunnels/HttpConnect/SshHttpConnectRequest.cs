// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>What the header section of a request asks for.</summary>
/// <remarks>Specification: RFC 9110 section 9.3.6; RFC 9112 sections 3 and 5.</remarks>
/// <param name="Status">The status that refuses the request, or 0 when it can be served.</param>
/// <param name="Target">Where the tunnel is to go, when the request can be served.</param>
/// <param name="Authorization">The value of <c>Proxy-Authorization</c>, when there is one.</param>
internal readonly record struct SshHttpConnectRequest(
	int Status,
	SshForwardingEndpoint Target = default,
	string? Authorization = null)
{
	private const int BAD_REQUEST = 400;
	private const int METHOD_NOT_ALLOWED = 405;
	private const int VERSION_NOT_SUPPORTED = 505;

	private static readonly SearchValues<char> TokenCharacters =
		SearchValues.Create("!#$%&'*+-.^_`|~0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

	// What a host name or an IPv4 address is written with. The wider set of a URI, percent encoding among it, is not
	// taken: it would give one host several spellings.
	private static readonly SearchValues<char> HostCharacters =
		SearchValues.Create("-._0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

	/// <summary>
	/// Reads the lines of a header section, without the empty line that ends it. Every CR and LF in it is one of a pair.
	/// </summary>
	/// <remarks>
	/// Whatever another reader of the same bytes could take in another way is refused: no line is folded, no space stands
	/// before a colon, no field that says where a message ends or who sends it comes twice.
	/// </remarks>
	public static SshHttpConnectRequest Parse(ReadOnlySpan<byte> section)
	{
		string[] lines = Encoding.Latin1.GetString(section).Split("\r\n");
		string[] start = lines[0].Split(' ');

		if (start.Length != 3 || !IsToken(start[0]))
		{
			return new(BAD_REQUEST);
		}

		string version = start[2];

		if (version.Length != 8 || !version.StartsWith("HTTP/", StringComparison.Ordinal)
			|| !char.IsAsciiDigit(version[5]) || version[6] != '.' || !char.IsAsciiDigit(version[7]))
		{
			return new(BAD_REQUEST);
		}

		// A later minor version of HTTP/1 is read as 1.1.
		if (version[5] != '1')
		{
			return new(VERSION_NOT_SUPPORTED);
		}

		int hosts = 0;
		int lengths = 0;
		string? authorization = null;

		foreach (string line in lines.Skip(1))
		{
			int colon = line.IndexOf(':', StringComparison.Ordinal);

			if (colon < 0 || !IsToken(line.AsSpan(0, colon)) || line.Skip(colon + 1).Any(static c => (c < ' ' && c != '\t') || c == '\x7f'))
			{
				return new(BAD_REQUEST);
			}

			string name = line[..colon];
			string value = line[(colon + 1)..].Trim(' ', '\t');

			if (Is(name, "Host"))
			{
				hosts++;
			}
			else if (Is(name, "Transfer-Encoding") || (Is(name, "Content-Length") && (++lengths > 1 || value != "0")))
			{
				// A CONNECT has no content, and bytes taken for content would be taken for the tunnel by another.
				return new(BAD_REQUEST);
			}
			else if (Is(name, "Proxy-Authorization"))
			{
				if (authorization is not null)
				{
					return new(BAD_REQUEST);
				}

				authorization = value;
			}
		}

		if (hosts > 1 || (hosts == 0 && version[7] != '0'))
		{
			return new(BAD_REQUEST);
		}

		if (start[0] != "CONNECT")
		{
			return new(METHOD_NOT_ALLOWED);
		}

		return TargetOf(start[1]) is SshForwardingEndpoint target
			? new(0, target, authorization)
			: new(BAD_REQUEST);
	}

	// The authority form: a host, or an IPv6 address in brackets, and a port that is always written.
	private static SshForwardingEndpoint? TargetOf(string authority)
	{
		string host;
		int colon;

		if (authority.StartsWith('['))
		{
			int close = authority.IndexOf(']', StringComparison.Ordinal);

			if (close < 0 || authority.Contains('%', StringComparison.Ordinal)
				|| !IPAddress.TryParse(authority[1..close], out IPAddress? address)
				|| address.AddressFamily != AddressFamily.InterNetworkV6)
			{
				return null;
			}

			host = address.ToString();
			colon = close + 1;
		}
		else
		{
			colon = authority.IndexOf(':', StringComparison.Ordinal);

			if (colon <= 0 || authority.AsSpan(0, colon).ContainsAnyExcept(HostCharacters))
			{
				return null;
			}

			host = authority[..colon];
		}

		if (colon >= authority.Length || authority[colon] != ':')
		{
			return null;
		}

		ReadOnlySpan<char> digits = authority.AsSpan(colon + 1);

		return digits.Length is > 0 and <= 5 && !digits.ContainsAnyExceptInRange('0', '9')
			&& int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) is int port and > 0 and <= IPEndPoint.MaxPort
				? new SshForwardingEndpoint(host, port)
				: null;
	}

	private static bool IsToken(ReadOnlySpan<char> text) => !text.IsEmpty && !text.ContainsAnyExcept(TokenCharacters);

	private static bool Is(string name, string expected) => string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
}
