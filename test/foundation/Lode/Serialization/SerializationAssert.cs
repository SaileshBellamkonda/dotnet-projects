// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Reads and writes through <see cref="LodeSerializer"/> for the tests.
/// </summary>
internal static class SerializationAssert
{
	/// <summary>Deserializes a text with the hand-written context.</summary>
	/// <typeparam name="T">The type that is bound.</typeparam>
	/// <param name="text">The document.</param>
	/// <param name="options">The options of the context, or null for the defaults.</param>
	/// <returns>The result, with any diagnostics.</returns>
	public static LodeDeserializeResult<T> Read<T>(string text, LodeSerializerOptions? options = null)
	{
		byte[] utf8 = Encoding.UTF8.GetBytes(text);
		return LodeInput.Attempt(() => LodeSerializer.Deserialize<T>(utf8, new HandContext(options)));
	}

	/// <summary>Deserializes a text that has to succeed without diagnostics.</summary>
	/// <typeparam name="T">The type that is bound.</typeparam>
	/// <param name="text">The document.</param>
	/// <param name="options">The options of the context, or null for the defaults.</param>
	/// <returns>The bound value.</returns>
	public static T Value<T>(string text, LodeSerializerOptions? options = null)
	{
		LodeDeserializeResult<T> result = Read<T>(text, options);
		Assert.Empty(result.Diagnostics);
		Assert.True(result.Succeeded);
		// A read without diagnostics has a value.
		return result.Value!;
	}

	/// <summary>Deserializes a text that has to fail.</summary>
	/// <typeparam name="T">The type that is bound.</typeparam>
	/// <param name="text">The document.</param>
	/// <param name="options">The options of the context, or null for the defaults.</param>
	/// <returns>The code and position of each diagnostic.</returns>
	public static (string Code, int Line, int Column)[] Errors<T>(string text, LodeSerializerOptions? options = null)
	{
		LodeDeserializeResult<T> result = Read<T>(text, options);
		Assert.False(result.Succeeded);
		Assert.Null(result.Value);
		return [.. result.Diagnostics.Select(d => (d.Code, d.Line, d.Column))];
	}

	/// <summary>Writes a value in the canonical compact form.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="value">The value to write.</param>
	/// <param name="options">The options of the context, or null for the defaults.</param>
	/// <returns>The compact text.</returns>
	public static string Compact<T>(T value, LodeSerializerOptions? options = null)
		=> CanonicalOutput.Compact(LodeInput.Attempt(() => LodeSerializer.SerializeToNode(value, new HandContext(options))));

	/// <summary>Serializes a value and reads the bytes back.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="value">The value to write.</param>
	/// <param name="options">The options of the context, or null for the defaults.</param>
	/// <returns>The value that was read.</returns>
	public static T RoundTrip<T>(T value, LodeSerializerOptions? options = null)
	{
		byte[] bytes = LodeInput.Attempt(() => LodeSerializer.Serialize(value, new HandContext(options)));
		return Value<T>(Encoding.UTF8.GetString(bytes), options);
	}
}
