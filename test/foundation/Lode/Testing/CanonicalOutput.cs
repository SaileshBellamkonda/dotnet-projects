// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Lode.Testing;

/// <summary>
/// Writes the compact form and JSON for the tests.
/// </summary>
internal static class CanonicalOutput
{
	/// <summary>Writes a value that has a text in the compact form.</summary>
	/// <param name="document">The value.</param>
	/// <param name="sorted">Whether the entries are sorted.</param>
	/// <returns>The text written.</returns>
	public static string Compact(LodeNode document, bool sorted = false)
	{
		ArrayBufferWriter<byte> output = new();
		Assert.True(LodeInput.Attempt(() => new CompactWriter(output, sorted: sorted).TryWrite(document, out _)));
		return Encoding.UTF8.GetString(output.WrittenSpan);
	}

	/// <summary>Writes a value that has a JSON form.</summary>
	/// <param name="document">The value.</param>
	/// <returns>The JSON.</returns>
	public static string Json(LodeNode document)
	{
		ArrayBufferWriter<byte> output = new();
		Assert.True(LodeInput.Attempt(() => LodeToJson.TryWrite(document, output, out _)));
		return Encoding.UTF8.GetString(output.WrittenSpan);
	}
}
