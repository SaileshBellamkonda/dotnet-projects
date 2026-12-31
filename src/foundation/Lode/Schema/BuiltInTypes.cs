// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Schema;

/// <summary>
/// The types that every schema has.
/// </summary>
internal static class BuiltInTypes
{
	/// <summary>Says whether a name is that of a built-in type.</summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	public static bool Contains(string name)
		=> name is "any" or "bool" or "int" or "number" or "float" or "string" or "bytes" or "datetime" or "date" or "time" or "duration" or "uuid"
			or "ip" or "uri";

	/// <summary>Says whether a value is of a built-in type.</summary>
	/// <param name="name">The name of the type.</param>
	/// <param name="value">The value.</param>
	/// <returns><see langword="true"/> when it is; nothing is converted.</returns>
	public static bool Matches(string name, LodeNode value)
		=> name switch
		{
			"any" => true,
			"bool" => value is LodeBoolean,
			"int" => value is LodeInteger,
			"number" => value is LodeInteger or LodeNumber,
			"float" => value is LodeFloat,
			"string" => value is LodeString,
			"bytes" => value is LodeBytes,
			"datetime" => value is LodeTimestamp,
			"date" => value is LodeDate,
			"time" => value is LodeTime,
			"duration" => value is LodeDuration,
			"uuid" => value is LodeUuid,
			"ip" => value is LodeIpAddress,
			"uri" => value is LodeUri,
			_ => false,
		};
}
