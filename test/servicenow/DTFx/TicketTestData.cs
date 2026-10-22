// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Builds the inputs, rules and ticket rows that the ticket-dedup tests share.
/// </summary>
internal static class TicketTestData
{
	/// <summary>A rule that matches two tickets with the same short description.</summary>
	public const string EQUAL_TITLES_RULE = """{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""";

	/// <summary>A rule that matches a candidate whose short description is contained in the primary's.</summary>
	public const string CONTAINED_TITLE_RULE = """{"in":[{"var":"candidate.short_description"},{"var":"primary.short_description"}]}""";

	/// <summary>
	/// Builds a comparison rule from JSON text, as a caller would.
	/// </summary>
	/// <param name="json">The rule as JSON text.</param>
	/// <returns>The rule, with its string literals as written.</returns>
	public static JObject Rule(string json) => TicketComparisonRules.Parse(json);

	/// <summary>
	/// Creates one ticket row as a product would return it.
	/// </summary>
	/// <param name="number">The number.</param>
	/// <param name="title">The short description.</param>
	/// <param name="description">The description, or <see langword="null"/>.</param>
	/// <returns>The row.</returns>
	public static Dictionary<string, string?> Row(string number, string? title, string? description = null)
		=> new(StringComparer.Ordinal)
		{
			["number"] = number,
			["sys_id"] = "sys-" + number,
			["short_description"] = title,
			["description"] = description,
		};

	/// <summary>
	/// Creates a valid input for one group with the equal-titles rule and a resolution.
	/// </summary>
	/// <param name="groups">The assignment groups; one called <c>g1</c> by default.</param>
	/// <returns>The input.</returns>
	public static TicketDedupInputV1 Input(params IReadOnlyList<string> groups)
		=> new("incident", groups.Count == 0 ? ["g1"] : groups, Rule(EQUAL_TITLES_RULE))
		{
			Resolution = new TicketResolutionV1(new Dictionary<string, string>
			{
				["state"] = "7",
				["close_notes"] = "Duplicate of {primary.id}",
			}),
		};

	/// <summary>
	/// Creates a valid find request for the given groups and rule.
	/// </summary>
	/// <param name="rule">The comparison rule.</param>
	/// <param name="groups">The assignment groups.</param>
	/// <returns>The request.</returns>
	public static TicketDuplicateFindRequestV1 Find(string rule, params IReadOnlyList<string> groups)
		=> new("incident", groups.Count == 0 ? ["g1"] : groups, Rule(rule));

	/// <summary>
	/// Creates a record as the find activity reports it.
	/// </summary>
	/// <param name="group">The group.</param>
	/// <param name="number">The number.</param>
	/// <returns>The record.</returns>
	public static TicketRecordV1 Record(string group, string number) => new(number, "sys-" + number, group);

	/// <summary>
	/// Flattens the duplicates of a find result into <c>primaryGroup:primary&gt;duplicateGroup:duplicate</c> lines, in the order they were found.
	/// </summary>
	/// <param name="result">The result.</param>
	/// <returns>One line per duplicate.</returns>
	public static List<string> Flatten(TicketDuplicateFindResultV1 result)
		=> Flatten(result.Duplicates);

	/// <summary>
	/// Flattens the duplicates into <c>primaryGroup:primary&gt;duplicateGroup:duplicate</c> lines, in the order they were found.
	/// </summary>
	/// <param name="duplicates">The duplicates.</param>
	/// <returns>One line per duplicate.</returns>
	public static List<string> Flatten(Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>> duplicates)
	{
		List<string> lines = [];
		foreach ((string primaryGroup, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>> byPrimary) in duplicates)
		{
			foreach ((string primary, Dictionary<string, IReadOnlyList<TicketRecordV1>> byGroup) in byPrimary)
			{
				foreach ((string duplicateGroup, IReadOnlyList<TicketRecordV1> list) in byGroup)
				{
					lines.AddRange(list.Select(duplicate => $"{primaryGroup}:{primary}>{duplicateGroup}:{duplicate.Id}"));
				}
			}
		}

		return lines;
	}
}
