// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The token of a persisted confirmed commit (RFC 6241 section 8.4). Whoever holds it confirms or cancels the commit, so it is never logged and never part of an intent.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static partial class NetConfPersistToken
{
	private const int RANDOM_BYTES = 32;

	/// <summary>Makes a token of 256 random bits.</summary>
	internal static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RANDOM_BYTES));

	/// <summary>Checks a token of the caller: 16 to 256 letters, digits, <c>.</c>, <c>_</c>, <c>~</c> or <c>-</c>.</summary>
	/// <exception cref="ArgumentException">The token is not one; the message does not repeat it.</exception>
	internal static void Validate(string? token)
	{
		if (token is null || !Safe().IsMatch(token))
		{
			throw new ArgumentException("A NETCONF persist token is 16 to 256 ASCII letters, digits, dots, underscores, tildes or hyphens.", nameof(token));
		}
	}

	[GeneratedRegex(@"^[A-Za-z0-9._~\-]{16,256}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Safe();
}
