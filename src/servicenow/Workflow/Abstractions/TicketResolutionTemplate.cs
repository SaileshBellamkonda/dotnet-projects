// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Expands the placeholders in the values of a <see cref="TicketResolutionV1"/> for one duplicate ticket.
/// </summary>
/// <remarks>
/// <para>
/// A value may name <c>{primary.id}</c>, <c>{primary.recordId}</c>, <c>{primary.group}</c>, <c>{duplicate.id}</c> and <c>{duplicate.group}</c> (see the
/// <c>PLACEHOLDER_*</c> constants of <see cref="ServiceNowWorkflowConstants"/>); write <c>{{</c> and <c>}}</c> for literal braces. A placeholder that is not known, and a brace that
/// is not paired, is an error: it is reported by <see cref="Check"/> and makes <see cref="Expand"/> throw, and it is never left in the ticket as text. Substituted
/// values are inserted as they are and are not expanded again.
/// </para>
/// <para>
/// The product-independent base of the steps uses this class, and an override of the resolve step can use it to expand the same placeholders.
/// </para>
/// </remarks>
public static class TicketResolutionTemplate
{
	private static readonly string[] _knownPlaceholders =
	[
		ServiceNowWorkflowConstants.PLACEHOLDER_PRIMARY_ID,
		ServiceNowWorkflowConstants.PLACEHOLDER_PRIMARY_RECORD_ID,
		ServiceNowWorkflowConstants.PLACEHOLDER_PRIMARY_GROUP,
		ServiceNowWorkflowConstants.PLACEHOLDER_DUPLICATE_ID,
		ServiceNowWorkflowConstants.PLACEHOLDER_DUPLICATE_GROUP,
	];

	private const int MAX_REPORTED_NAME_LENGTH = 64;

	/// <summary>
	/// Gets the names of the placeholders a template may use, without the braces.
	/// </summary>
	/// <value>The five placeholders, in a fixed order.</value>
	public static IReadOnlyList<string> KnownPlaceholders => _knownPlaceholders;

	/// <summary>
	/// Checks a template without expanding it.
	/// </summary>
	/// <param name="template">The template to check.</param>
	/// <returns>A message that names the first problem, or <see langword="null"/> when every placeholder is known and every brace is paired.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
	public static string? Check(string template)
	{
		ArgumentNullException.ThrowIfNull(template);
		return Scan(template, null, null);
	}

	/// <summary>
	/// Expands a template for one duplicate ticket.
	/// </summary>
	/// <param name="template">The template, for example <c>Duplicate of {primary.id}</c>.</param>
	/// <param name="item">The duplicate and its primary.</param>
	/// <returns>The template with each placeholder replaced and each doubled brace reduced to one.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="template"/> or <paramref name="item"/> is <see langword="null"/>.</exception>
	/// <exception cref="FormatException"><paramref name="template"/> names an unknown placeholder or has an unpaired brace.</exception>
	public static string Expand(string template, TicketDuplicateResolveItemV1 item)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(item);
		StringBuilder output = new(template.Length);
		return Scan(template, output, item) is { } error ? throw new FormatException(error) : output.ToString();
	}

	/// <summary>
	/// Expands every value of a resolution for one duplicate ticket.
	/// </summary>
	/// <param name="resolution">The resolution whose values are templates.</param>
	/// <param name="item">The duplicate and its primary.</param>
	/// <returns>A new dictionary with the same field names and the expanded values.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="resolution"/> or <paramref name="item"/> is <see langword="null"/>.</exception>
	/// <exception cref="FormatException">A value names an unknown placeholder or has an unpaired brace.</exception>
	public static Dictionary<string, string> ExpandAll(TicketResolutionV1 resolution, TicketDuplicateResolveItemV1 item)
	{
		ArgumentNullException.ThrowIfNull(resolution);
		ArgumentNullException.ThrowIfNull(item);
		Dictionary<string, string> expanded = new(resolution.Fields.Count, StringComparer.Ordinal);
		foreach ((string field, string template) in resolution.Fields)
		{
			expanded[field] = Expand(template, item);
		}

		return expanded;
	}

	private static string? Scan(string template, StringBuilder? output, TicketDuplicateResolveItemV1? item)
	{
		int index = 0;
		while (index < template.Length)
		{
			char current = template[index];
			bool doubled = index + 1 < template.Length && template[index + 1] == current;
			switch (current)
			{
				case '{' when doubled:
				case '}' when doubled:
					output?.Append(current);
					index += 2;
					break;
				case '{':
					int close = template.IndexOf('}', index + 1);
					if (close < 0)
					{
						return string.Create(CultureInfo.InvariantCulture, $"The template has a '{{' at position {index} that is not closed; write '{{{{' for a literal brace.");
					}

					string name = template[(index + 1)..close];
					if (Array.IndexOf(_knownPlaceholders, name) < 0)
					{
						string shown = name.Length > MAX_REPORTED_NAME_LENGTH ? name[..MAX_REPORTED_NAME_LENGTH] + "..." : name;
						return string.Create(CultureInfo.InvariantCulture, $"The template names an unknown placeholder '{{{shown}}}'; the known placeholders are {string.Join(", ", _knownPlaceholders)}.");
					}

					output?.Append(Resolve(name, item!));
					index = close + 1;
					break;
				case '}':
					return string.Create(CultureInfo.InvariantCulture, $"The template has a '}}' at position {index} that is not opened; write '}}}}' for a literal brace.");
				default:
					output?.Append(current);
					index++;
					break;
			}
		}

		return null;
	}

	private static string Resolve(string name, TicketDuplicateResolveItemV1 item) => name switch
	{
		ServiceNowWorkflowConstants.PLACEHOLDER_PRIMARY_ID => item.Primary.Id,
		ServiceNowWorkflowConstants.PLACEHOLDER_PRIMARY_RECORD_ID => item.Primary.RecordId,
		ServiceNowWorkflowConstants.PLACEHOLDER_PRIMARY_GROUP => item.Primary.Group,
		ServiceNowWorkflowConstants.PLACEHOLDER_DUPLICATE_ID => item.Duplicate.Id,
		ServiceNowWorkflowConstants.PLACEHOLDER_DUPLICATE_GROUP => item.Duplicate.Group,
		_ => throw new InvalidOperationException("Unknown placeholder."),
	};
}
