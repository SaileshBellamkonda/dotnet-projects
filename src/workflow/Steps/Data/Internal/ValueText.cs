// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.Workflow.Steps.Data.Internal;

/// <summary>
/// The text of a value of a database that has no JSON type. <c>Database/Export</c> and the results of <c>Database/Query</c> and <c>Database/Scalar</c> take
/// it from here, so that they write the same, and none of it depends on the culture.
/// </summary>
internal static class ValueText
{
	/// <summary>
	/// Gets the culture to set while a type of a provider, such as a range of PostgreSQL, writes its text: the invariant one with dates and times year
	/// first, and a <c>Z</c> or an offset on a time that has one.
	/// </summary>
	public static CultureInfo ProviderCulture { get; } = CreateProviderCulture();

	/// <summary>Gets a date as <c>yyyy-MM-dd</c>.</summary>
	public static string Of(DateOnly value) => value.ToString("O", CultureInfo.InvariantCulture);

	/// <summary>Gets a time of day as <c>HH:mm:ss.fffffff</c>.</summary>
	public static string Of(TimeOnly value) => value.ToString("O", CultureInfo.InvariantCulture);

	/// <summary>Gets a duration as <c>[-][d.]hh:mm:ss[.fffffff]</c>.</summary>
	public static string Of(TimeSpan value) => value.ToString("c", CultureInfo.InvariantCulture);

	/// <summary>Gets a bit string as its digits, in order.</summary>
	public static string Of(BitArray value) => string.Create(value.Length, value, static (chars, bits) =>
	{
		for (int index = 0; index < chars.Length; index++)
		{
			chars[index] = bits[index] ? '1' : '0';
		}
	});

	private static CultureInfo CreateProviderCulture()
	{
		CultureInfo culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
		culture.DateTimeFormat.ShortDatePattern = "yyyy'-'MM'-'dd";
		culture.DateTimeFormat.ShortTimePattern = "HH':'mm':'ss.FFFFFFF";
		culture.DateTimeFormat.LongTimePattern = "HH':'mm':'ss.FFFFFFFK";
		return CultureInfo.ReadOnly(culture);
	}
}
