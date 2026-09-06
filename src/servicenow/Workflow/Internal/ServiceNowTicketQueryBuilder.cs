// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Internal;

/// <summary>
/// Builds the ServiceNow encoded query (<c>sysparm_query</c>) for one assignment group of a ticket-dedup run, and checks the
/// names that end up in the URL or the query.
/// </summary>
/// <remarks>
/// <para>
/// A ServiceNow encoded query is a list of conditions joined by <c>^</c> (AND). <c>^OR</c> starts an OR condition, <c>^NQ</c> starts a new
/// query (an OR of whole queries), <c>^ORDERBY{field}</c> and <c>^ORDERBYDESC{field}</c> sort, and a literal caret inside a value is written
/// <c>^^</c>. The caller's filter is provider-native, so this class only changes its structure: the group condition is put in front of every
/// <c>^NQ</c> segment (so the filter can never widen the group), and any <c>ORDERBY</c> in the filter is replaced by the run's own ordering,
/// which is the one that makes the offset paging and the "oldest ticket is primary" rule deterministic.
/// </para>
/// <para>
/// The caret handling (<c>^^</c>), the dot-walked condition <c>assignment_group.name=</c> and the position of <c>ORDERBY</c> after the last
/// <c>^NQ</c> segment follow the ServiceNow documentation as the repository's code uses it. They are covered by unit tests of the strings this
/// class produces but have not been run against a live ServiceNow instance.
/// </para>
/// </remarks>
internal static partial class ServiceNowTicketQueryBuilder
{
	/// <summary>The field that holds the assignment group of a ticket.</summary>
	internal const string GROUP_FIELD = "assignment_group";

	/// <summary>The operator that joins a condition with the one in front of it.</summary>
	private const string OR = "OR";

	/// <summary>The field that breaks ties in the ordering, so that offset paging never skips or repeats a row.</summary>
	internal const string TIE_BREAK_FIELD = "sys_id";

	private const string ORDER_BY = "ORDERBY";

	private const string ORDER_BY_DESC = "ORDERBYDESC";

	private const string NEW_QUERY = "NQ";

	[GeneratedRegex("^[0-9a-fA-F]{32}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex GetSysIdRegex();

	[GeneratedRegex("^[a-z][a-z0-9_]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex GetTableNameRegex();

	[GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*(\\.[A-Za-z_][A-Za-z0-9_]*)*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex GetFieldNameRegex();

	/// <summary>
	/// Determines whether a value is a ServiceNow <c>sys_id</c>: exactly 32 hexadecimal characters.
	/// </summary>
	/// <param name="value">The value to test.</param>
	/// <returns><see langword="true"/> for a <c>sys_id</c>; otherwise <see langword="false"/>.</returns>
	internal static bool IsSysId(string? value) => value is not null && GetSysIdRegex().IsMatch(value);

	/// <summary>
	/// Checks that a ticket type names a ServiceNow table and returns it.
	/// </summary>
	/// <param name="ticketType">The ticket type, for example <c>incident</c>.</param>
	/// <returns>The table name.</returns>
	/// <exception cref="ArgumentException"><paramref name="ticketType"/> is not a lower-case table name.</exception>
	internal static string RequireTableName(string ticketType)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(ticketType);
		return GetTableNameRegex().IsMatch(ticketType)
			? ticketType
			: throw new ArgumentException("The ticket type must be a ServiceNow table name: lower-case letters, digits and underscores, starting with a letter.", nameof(ticketType));
	}

	/// <summary>
	/// Checks that a value is a field name (dot-walked names such as <c>cmdb_ci.name</c> included) and returns it.
	/// </summary>
	/// <param name="field">The field name.</param>
	/// <param name="paramName">The name of the parameter that carried it, for the exception.</param>
	/// <returns>The field name.</returns>
	/// <exception cref="ArgumentException"><paramref name="field"/> is not a field name.</exception>
	internal static string RequireFieldName(string field, string paramName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(field, paramName);
		return GetFieldNameRegex().IsMatch(field)
			? field
			: throw new ArgumentException("A ServiceNow field name holds letters, digits and underscores, with dots only between the parts of a dot-walked name.", paramName);
	}

	/// <summary>
	/// Escapes a value for use in an encoded query: every <c>^</c> becomes <c>^^</c>.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The escaped value.</returns>
	internal static string EscapeValue(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		return value.Replace("^", "^^", StringComparison.Ordinal);
	}

	/// <summary>
	/// Builds the condition that selects one assignment group.
	/// </summary>
	/// <param name="assignmentGroup">The group's <c>sys_id</c> (32 hexadecimal characters) or its name.</param>
	/// <returns><c>assignment_group={sys_id}</c> for a <c>sys_id</c>; otherwise the dot-walked <c>assignment_group.name={name}</c>.</returns>
	internal static string BuildGroupClause(string assignmentGroup)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(assignmentGroup);
		return IsSysId(assignmentGroup)
			? $"{GROUP_FIELD}={assignmentGroup}"
			: $"{GROUP_FIELD}.name={EscapeValue(assignmentGroup)}";
	}

	/// <summary>
	/// Builds the complete encoded query for one assignment group.
	/// </summary>
	/// <param name="assignmentGroup">The group's <c>sys_id</c> or name.</param>
	/// <param name="filter">The caller's provider-native filter, which may hold <c>^NQ</c> segments and an <c>ORDERBY</c>, or <see langword="null"/>.</param>
	/// <param name="orderBy">The field to order by.</param>
	/// <param name="orderDescending"><see langword="true"/> to order from the highest value down.</param>
	/// <returns>The group condition in front of every segment of the filter, then the ordering.</returns>
	/// <exception cref="ArgumentException"><paramref name="assignmentGroup"/> is blank or <paramref name="orderBy"/> is not a field name.</exception>
	internal static string Build(string assignmentGroup, string? filter, string orderBy, bool orderDescending)
	{
		string groupClause = BuildGroupClause(assignmentGroup);
		RequireFieldName(orderBy, nameof(orderBy));

		StringBuilder query = new();
		bool first = true;
		foreach (List<string> segment in SplitSegments(filter))
		{
			if (!first)
			{
				query.Append('^').Append(NEW_QUERY);
			}

			query.Append(groupClause);
			foreach (string condition in segment)
			{
				query.Append('^').Append(condition);
			}

			first = false;
		}

		query.Append('^').Append(orderDescending ? ORDER_BY_DESC : ORDER_BY).Append(orderBy);
		if (!string.Equals(orderBy, TIE_BREAK_FIELD, StringComparison.Ordinal))
		{
			query.Append('^').Append(ORDER_BY).Append(TIE_BREAK_FIELD);
		}

		return query.ToString();
	}

	/// <summary>
	/// Splits a filter into its <c>^NQ</c> segments, each a list of conditions, dropping every <c>ORDERBY</c> condition. Always returns at least
	/// one (possibly empty) segment.
	/// </summary>
	private static List<List<string>> SplitSegments(string? filter)
	{
		List<List<string>> segments = [[]];
		if (string.IsNullOrWhiteSpace(filter))
		{
			return segments;
		}

		foreach (string token in SplitTokens(filter))
		{
			string condition = token;
			if (condition.StartsWith(NEW_QUERY, StringComparison.Ordinal))
			{
				// "^NQ" is followed directly by the first condition of the next query.
				segments.Add([]);
				condition = condition[NEW_QUERY.Length..];
			}

			if (condition.Length == 0 || condition.StartsWith(ORDER_BY, StringComparison.Ordinal))
			{
				continue;
			}

			// "^OR" joins the condition in front of it. In front of the first condition of a segment that is the group condition, so the filter would widen the group.
			if (segments[^1].Count == 0 && condition.StartsWith(OR, StringComparison.Ordinal))
			{
				throw new ArgumentException("A ticket filter cannot start a query with OR: it would join the assignment group condition and widen the group.", nameof(filter));
			}

			segments[^1].Add(condition);
		}

		return segments;
	}

	/// <summary>
	/// Splits an encoded query at each single <c>^</c>. A doubled <c>^^</c> is an escaped caret and stays inside its token.
	/// </summary>
	private static List<string> SplitTokens(string query)
	{
		List<string> tokens = [];
		StringBuilder current = new();
		for (int index = 0; index < query.Length; index++)
		{
			char character = query[index];
			if (character != '^')
			{
				current.Append(character);
			}
			else if (index + 1 < query.Length && query[index + 1] == '^')
			{
				current.Append("^^");
				index++;
			}
			else
			{
				tokens.Add(current.ToString());
				current.Clear();
			}
		}

		tokens.Add(current.ToString());
		return tokens;
	}
}
