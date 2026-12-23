// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>The answer of a proxy to a CONNECT, which is not trusted: its status and what it asks for.</summary>
/// <remarks>Specification: RFC 9110 sections 11.6.1, 11.7.1 and 15.2; RFC 9112 sections 2.2, 4 and 5.</remarks>
/// <param name="Status">The status code of the final answer.</param>
/// <param name="AsksForBasic">Whether the answer challenges for the <c>Basic</c> scheme.</param>
internal readonly record struct SshHttpConnectResponse(int Status, bool AsksForBasic)
{
	private const string CHALLENGE_FIELD = "Proxy-Authenticate:";
	private const int SWITCHING_PROTOCOLS = 101;
	private const int PROXY_AUTHENTICATION_REQUIRED = 407;

	/// <summary>
	/// Reads the header section of the final answer, one octet at a time so that nothing behind it is taken: that is the
	/// server's. Interim answers count against the same limit.
	/// </summary>
	/// <param name="stream">The carrier to the proxy.</param>
	/// <param name="most">The most octets all header sections take together.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the answer, or what is wrong with what the proxy sent.
	/// </returns>
	public static async ValueTask<(SshHttpConnectResponse Response, string? Fault)> ReadAsync(
		Stream stream,
		int most,
		CancellationToken cancellationToken)
	{
		List<byte> section = [];
		byte[] octet = new byte[1];
		int read = 0;

		while (true)
		{
			if (read == most)
			{
				return (default, "sent a header section that is too long");
			}

			if (await stream.ReadAsync(octet, cancellationToken).ConfigureAwait(false) == 0)
			{
				return (default, "closed the connection before the end of its answer");
			}

			read++;
			bool afterReturn = section.Count > 0 && section[^1] == '\r';

			// A CR or LF on its own ends a line for one reader and not for another.
			if (afterReturn != (octet[0] == '\n'))
			{
				return (default, "sent a line that does not end in CR LF");
			}

			section.Add(octet[0]);

			if (octet[0] != '\n' || section.Count < 4 || section[^3] != '\n')
			{
				continue;
			}

			// Without the empty line that ends it.
			string[] lines = Encoding.Latin1.GetString([.. section], 0, section.Count - 4).Split("\r\n");

			if (StatusOf(lines[0]) is not int status || status == SWITCHING_PROTOCOLS)
			{
				return (default, "did not answer with an HTTP status line");
			}

			// An interim answer: the one that counts follows.
			if (status < 200)
			{
				section.Clear();

				continue;
			}

			return (new(status, status == PROXY_AUTHENTICATION_REQUIRED && AsksForBasicIn(lines)), null);
		}
	}

	// HTTP/1.x, a space, three digits, and then nothing or a space and a reason that nobody reads.
	private static int? StatusOf(string line) =>
		line.Length >= 12 && line.StartsWith("HTTP/1.", StringComparison.Ordinal) && char.IsAsciiDigit(line[7]) && line[8] == ' '
			&& char.IsAsciiDigit(line[9]) && char.IsAsciiDigit(line[10]) && char.IsAsciiDigit(line[11])
			&& (line.Length == 12 || line[12] == ' ')
			&& line[9] != '0'
				? ((line[9] - '0') * 100) + ((line[10] - '0') * 10) + (line[11] - '0')
				: null;

	private static bool AsksForBasicIn(string[] lines)
	{
		StringBuilder value = new();
		bool challenge = false;

		foreach (string line in lines.Skip(1))
		{
			// A line that begins with a space or a tab goes on with the field before it (RFC 9112 section 5.2).
			if (line.StartsWith(' ') || line.StartsWith('\t'))
			{
				if (challenge)
				{
					value.Append(' ').Append(line.AsSpan().Trim(" \t"));
				}
			}
			else
			{
				challenge = line.StartsWith(CHALLENGE_FIELD, StringComparison.OrdinalIgnoreCase);

				// A second field adds to the list of the first.
				if (challenge)
				{
					value.Append(',').Append(line.AsSpan(CHALLENGE_FIELD.Length));
				}
			}
		}

		return NamesBasic(value.ToString());
	}

	// The list of challenges is split at its commas, those inside quoted strings not counted: what follows a comma starts
	// with the scheme of a further challenge or with a parameter of the last, whose name is followed by an equals sign.
	private static bool NamesBasic(string challenges)
	{
		bool quoted = false;
		int start = 0;

		for (int index = 0; index <= challenges.Length; index++)
		{
			if (index < challenges.Length)
			{
				if (quoted && challenges[index] == '\\')
				{
					index++;

					continue;
				}

				quoted ^= challenges[index] == '"';

				if (quoted || challenges[index] != ',')
				{
					continue;
				}
			}

			ReadOnlySpan<char> part = challenges.AsSpan(start, Math.Min(index, challenges.Length) - start).Trim(" \t");
			start = index + 1;

			if (part.StartsWith("Basic", StringComparison.OrdinalIgnoreCase)
				&& (part.Length == 5 || (part[5] is ' ' or '\t' && !part[5..].TrimStart(" \t").StartsWith("="))))
			{
				return true;
			}
		}

		return false;
	}
}
