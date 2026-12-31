// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions.Testing;

/// <summary>
/// Writes a value in a short notation of the tests, which shows the kind and the content of every value.
/// </summary>
/// <remarks>
/// <para>
/// It does not use the writer under test.
/// </para>
/// <para>
/// <c>null</c>, <c>true</c>, <c>42</c>, <c>n:19.90</c>, <c>f:NaN</c>, <c>"text"</c>, <c>bytes:CAFE</c>,
/// <c>ts:2026-12-12T09:30:00.0000000+00:00</c>, <c>date:2026-12-12</c>, <c>time:09:30:00.0000000</c>,
/// <c>ticks:10</c>, <c>uuid:...</c>, <c>ip:...</c>, <c>uri:...</c>, <c>[1, 2]</c>, <c>{a: 1}</c>, <c>@name</c> and
/// <c>@name(payload)</c>.
/// </para>
/// </remarks>
internal static class LodeNotation
{
	/// <summary>Gets the notation of a value.</summary>
	/// <param name="node">The value.</param>
	/// <returns>The notation.</returns>
	public static string Of(LodeNode node)
		=> node switch
		{
			LodeNull => "null",
			LodeBoolean boolean => boolean.Value ? "true" : "false",
			LodeInteger integer => integer.Value.ToString(CultureInfo.InvariantCulture),
			LodeNumber number => "n:" + number.Text,
			LodeFloat real => "f:" + real.Value.ToString(CultureInfo.InvariantCulture),
			LodeString text => "\"" + text.Value + "\"",
			LodeBytes bytes => "bytes:" + Convert.ToHexString(bytes.Value.Span),
			LodeTimestamp timestamp => "ts:" + timestamp.Value.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffffzzz", CultureInfo.InvariantCulture),
			LodeDate date => "date:" + date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			LodeTime time => "time:" + time.Value.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
			LodeDuration duration => "ticks:" + duration.Value.Ticks.ToString(CultureInfo.InvariantCulture),
			LodeUuid uuid => "uuid:" + uuid.Value.ToString("D"),
			LodeIpAddress address => "ip:" + address.Value,
			LodeUri uri => "uri:" + uri.Text,
			LodeList list => "[" + string.Join(", ", list.Items.Select(Of)) + "]",
			LodeMap map => "{" + string.Join(", ", map.Entries.Select(e => e.Key + ": " + Of(e.Value))) + "}",
			LodeTagged tagged => "@" + tagged.Name + (tagged.Payload is null ? string.Empty : "(" + Of(tagged.Payload) + ")"),
			_ => node.Kind.ToString(),
		};
}
