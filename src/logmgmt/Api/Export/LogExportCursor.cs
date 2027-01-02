// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Api.Export;

/// <summary>The position after the last entry sent, bound to the request that it belongs to.</summary>
internal static class LogExportCursor
{
	public static string Encode(LogExportRequest request, DateTimeOffset receivedAt, Guid id)
		=> Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
			string.Create(CultureInfo.InvariantCulture, $"{Binding(request)}|{receivedAt.UtcTicks}|{id:N}")));

	public static bool TryDecode(LogExportRequest request, string cursor, out DateTimeOffset receivedAt, out Guid id)
	{
		receivedAt = default;
		id = default;
		if (cursor.Length > 200 || !Base64Url.IsValid(cursor))
		{
			return false;
		}

		string[] parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor)).Split('|');
		if (parts.Length != 3
			|| parts[0] != Binding(request)
			|| !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
			|| ticks > DateTimeOffset.MaxValue.UtcTicks
			|| !Guid.TryParseExact(parts[2], "N", out id))
		{
			return false;
		}

		receivedAt = new DateTimeOffset(ticks, TimeSpan.Zero);

		return true;
	}

	private static string Binding(LogExportRequest request)
	{
		string applications = request.ApplicationIds is null ? "all" : string.Join(',', request.ApplicationIds.Order());
		string text = string.Create(CultureInfo.InvariantCulture,
			$"{request.Destination}\n{request.ReceivedFrom?.UtcTicks}\n{request.ReceivedTo?.UtcTicks}\n{applications}\n{request.MinimumLevel}");

		return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));
	}
}
