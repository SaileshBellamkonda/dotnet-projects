// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Api.Security;

/// <summary>Names a caller for the query audit.</summary>
internal static class LogActor
{
	// The length the audit keeps.
	private const int MAXIMUM_LENGTH = 255;

	/// <summary>Gets the name of a caller.</summary>
	/// <param name="caller">The caller.</param>
	/// <returns>
	/// The subject, the name or the client id of the caller, or <see langword="null"/> when it has none. A name longer than
	/// the audit keeps is cut and ends with a hash of the whole name, so that two callers stay apart.
	/// </returns>
	public static string? Name(ClaimsPrincipal caller)
	{
		string? name = First(caller, "sub") ?? First(caller, ClaimTypes.NameIdentifier) ?? caller.Identity?.Name
			?? First(caller, "client_id") ?? First(caller, "appid") ?? First(caller, "azp");
		if (string.IsNullOrWhiteSpace(name))
		{
			return null;
		}

		if (name.Length <= MAXIMUM_LENGTH)
		{
			return name;
		}

		string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));

		return $"{name[..(MAXIMUM_LENGTH - hash.Length - 1)]}#{hash}";
	}

	private static string? First(ClaimsPrincipal caller, string claimType)
		=> caller.FindFirst(claimType)?.Value is { } value && !string.IsNullOrWhiteSpace(value) ? value : null;
}
