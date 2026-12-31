// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.OpsRotaPlus.Api.Calendar;

// The secret in the address of a feed: 32 random bytes as base64url text. The store keeps the SHA-256 of that text only.
internal static class CalendarToken
{
	private const int BYTES = 32;

	private const int LENGTH = 43;

	private static readonly SearchValues<char> _characters =
		SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

	public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(BYTES));

	// Text that cannot be a token is not looked up.
	public static byte[]? Hash(string token)
		=> token.Length == LENGTH && !token.AsSpan().ContainsAnyExcept(_characters) && Base64Url.IsValid(token)
			? SHA256.HashData(Encoding.UTF8.GetBytes(token))
			: null;
}
