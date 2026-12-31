// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Lode.Testing;

/// <summary>
/// Writes values for the tests.
/// </summary>
internal static class LodeOutput
{
	/// <summary>Writes a value that has a text and returns it.</summary>
	/// <param name="document">The value.</param>
	/// <returns>The text written.</returns>
	public static string Write(LodeNode document)
	{
		ArrayBufferWriter<byte> output = new();
		Assert.True(LodeInput.Attempt(() => new LodeWriter(output).TryWrite(document, out _)));
		return Encoding.UTF8.GetString(output.WrittenSpan);
	}
}
