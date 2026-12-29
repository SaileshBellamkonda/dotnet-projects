// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>A way of writing a host name that no other live session of this process uses.</summary>
/// <remarks>
/// <para>
/// On Linux .NET keeps one TLS session for a host name, as the name is written, and offers it to the next handshake with that name. A data
/// connection has to offer the session of its control connection, which a server can demand, and another sign-in to the same name replaces it:
/// to another port of the host is enough. A host name means the same in any case, so each live session writes it in a case of its own and keeps
/// its TLS session to itself. The certificate is matched against the name in any case.
/// </para>
/// <para>
/// A name with n letters has 2 to the power of n such ways. Past that many sessions at a time, two of them share one. An IP address is left as
/// it is: .NET keeps no session for it.
/// </para>
/// </remarks>
internal sealed class HostSpelling : IDisposable
{
	// 65,536 spellings are more than there are sessions at a time
	private const int MAX_LETTERS = 16;

	private static readonly Lock _gate = new();

	// For every name in use, how many sessions write it in each way
	private static readonly Dictionary<string, Dictionary<int, int>> _holders = new(StringComparer.OrdinalIgnoreCase);

	private readonly string _host;
	private int _variant;

	private HostSpelling(string host, string spelled, int variant)
	{
		_host = host;
		Spelled = spelled;
		_variant = variant;
	}

	/// <summary>Gets the name as this session writes it.</summary>
	public string Spelled { get; }

	/// <summary>Takes the first way of writing a name that no session uses, or else the least used one.</summary>
	/// <param name="host">The name, as configured.</param>
	/// <returns>The way of writing it, held until it is disposed.</returns>
	public static HostSpelling Take(string host)
	{
		int letters = IPAddress.TryParse(host, out _) ? 0 : Math.Min(MAX_LETTERS, host.Count(char.IsAsciiLetter));
		if (letters == 0)
		{
			return new HostSpelling(host, host, variant: -1);
		}

		lock (_gate)
		{
			if (!_holders.TryGetValue(host, out Dictionary<int, int>? held))
			{
				_holders[host] = held = [];
			}

			int variant = 0;
			while (variant < 1 << letters && held.ContainsKey(variant))
			{
				variant++;
			}

			if (variant == 1 << letters)
			{
				variant = held.MinBy(static entry => entry.Value).Key;
			}

			held[variant] = held.GetValueOrDefault(variant) + 1;
			return new HostSpelling(host, Spell(host, variant), variant);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		lock (_gate)
		{
			if (_variant < 0 || !_holders.TryGetValue(_host, out Dictionary<int, int>? held))
			{
				return;
			}

			if (--held[_variant] == 0)
			{
				_ = held.Remove(_variant);
				if (held.Count == 0)
				{
					_ = _holders.Remove(_host);
				}
			}

			_variant = -1;
		}
	}

	// The bits of the variant say which letters change their case; 0 leaves the name as configured
	private static string Spell(string host, int variant)
		=> string.Create(host.Length, (host, variant), static (characters, state) =>
		{
			int letter = 0;
			for (int index = 0; index < characters.Length; index++)
			{
				char character = state.host[index];
				bool change = char.IsAsciiLetter(character) && letter < MAX_LETTERS && (state.variant & (1 << letter++)) != 0;

				// The two cases of an ASCII letter differ in one bit
				characters[index] = change ? (char)(character ^ 0x20) : character;
			}
		});
}
