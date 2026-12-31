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
	public static LodeDeserializeResult<T> Read<T>(string text, LodeSerializerOptions? options = null)
	{
		byte[] utf8 = Encoding.UTF8.GetBytes(text);
		return LodeInput.Attempt(() => LodeSerializer.Deserialize<T>(utf8, new HandContext(options)));
	}

	public static T Value<T>(string text, LodeSerializerOptions? options = null)
	{
		LodeDeserializeResult<T> result = Read<T>(text, options);
		Assert.Empty(result.Diagnostics);
		Assert.True(result.Succeeded);
		return result.Value!;
	}

	public static (string Code, int Line, int Column)[] Errors<T>(string text, LodeSerializerOptions? options = null)
	{
		LodeDeserializeResult<T> result = Read<T>(text, options);
		Assert.False(result.Succeeded);
		Assert.Null(result.Value);
		return [.. result.Diagnostics.Select(d => (d.Code, d.Line, d.Column))];
	}

	public static string Compact<T>(T value, LodeSerializerOptions? options = null)
		=> CanonicalOutput.Compact(LodeInput.Attempt(() => LodeSerializer.SerializeToNode(value, new HandContext(options))));

	public static T RoundTrip<T>(T value, LodeSerializerOptions? options = null)
	{
		byte[] bytes = LodeInput.Attempt(() => LodeSerializer.Serialize(value, new HandContext(options)));
		return Value<T>(Encoding.UTF8.GetString(bytes), options);
	}
}
