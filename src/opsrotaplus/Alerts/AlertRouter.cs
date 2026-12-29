// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;

using GoldBull.OpsRotaPlus.Alerts.Internal;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>Turns a signal into the alerts it opens, updates or resolves.</summary>
public static class AlertRouter
{
	// The longest ticket reference that the alert store takes.
	private const int MAX_TICKET_LENGTH = 255;

	/// <summary>Groups a signal and gives each alert its key, assignment group, severity and ticket reference.</summary>
	/// <param name="signal">The signal of a parser.</param>
	/// <param name="source">The settings of its source.</param>
	/// <returns>The alerts and the rules that could not be evaluated.</returns>
	/// <remarks>
	/// The rules read <c>{"labels": {...}}</c>, the same path as in the alert data. A rule that cannot be evaluated
	/// matches nothing. With <see cref="AlertGrouping.Alert"/> no alert counts the ones the sender cut from the delivery
	/// (<see cref="AlertSignalV1.TruncatedCount"/>), so what the delivery lists as resolved can be resolved.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="signal"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
	public static AlertRouteResultV1 Route(AlertSignalV1 signal, AlertSourceOptions source)
	{
		ArgumentNullException.ThrowIfNull(signal);
		ArgumentNullException.ThrowIfNull(source);

		SortedSet<int> invalid = [];
		List<JsonLogicRule?> rules = [];
		for (int index = 0; index < source.Rules.Count; index++)
		{
			JsonLogicRule? rule = Compile(source.Rules[index]);
			rules.Add(rule);
			if (rule is null)
			{
				invalid.Add(index);
			}
		}

		List<AlertRouteV1> routes = [];
		if (source.GroupBy == AlertGrouping.Alert)
		{
			foreach (IGrouping<string, AlertSignalMemberV1> alert in signal.Members.GroupBy(Identity, StringComparer.Ordinal))
			{
				AlertSignalMemberV1 first = alert.FirstOrDefault(member => member.Status == AlertSignalStatusV1.Firing) ?? alert.First();
				AlertSignalV1 part = signal with
				{
					Status = first.Status,
					Labels = first.Labels,
					Annotations = first.Annotations,
					Members = [.. alert],

					// The alerts the sender cut are others; counted here, what this delivery resolves would never be resolved.
					TruncatedCount = 0
				};

				routes.Add(RouteOne(part, DedupKey("member", signal.Source, alert.Key), source, rules, invalid));
			}
		}
		else
		{
			routes.Add(RouteOne(signal, DedupKey("group", signal.Source, signal.GroupKey), source, rules, invalid));
		}

		return new AlertRouteResultV1 { Routes = routes, InvalidRules = [.. invalid] };
	}

	private static AlertRouteV1 RouteOne(
		AlertSignalV1 signal, string dedupKey, AlertSourceOptions source, List<JsonLogicRule?> rules, SortedSet<int> invalid)
	{
		JsonObject labels = [];
		foreach ((string name, string value) in signal.Labels)
		{
			labels[name] = value;
		}

		JsonObject data = new() { ["labels"] = labels };
		Guid? group = source.DefaultAssignmentGroup is { } fallback && fallback != Guid.Empty ? fallback : null;

		for (int index = 0; index < rules.Count; index++)
		{
			try
			{
				if (rules[index]?.IsMatch(data) == true)
				{
					group = source.Rules[index].AssignmentGroupId;
					break;
				}
			}
			catch (JsonLogicException)
			{
				invalid.Add(index);
			}
		}

		return new AlertRouteV1
		{
			DedupKey = dedupKey,
			AssignmentGroupId = group,
			Signal = signal with { Severity = Severity(signal, source), TicketReference = Ticket(signal, source) }
		};
	}

	private static JsonLogicRule? Compile(AlertRoutingRule rule)
	{
		if (rule.AssignmentGroupId == Guid.Empty || string.IsNullOrWhiteSpace(rule.Condition))
		{
			return null;
		}

		try
		{
			// The engine reads anything but an object with one operator as a literal, which would match every alert.
			return JsonNode.Parse(rule.Condition) is JsonObject { Count: 1 } condition
				? JsonLogicEngine.Default.Parse(condition)
				: null;
		}
		catch (Exception exception) when (exception is JsonException or JsonLogicException or ArgumentException)
		{
			return null;
		}
	}

	// The labels of a group often lack the severity, because its alerts differ in it; the highest of the firing ones counts.
	private static AlertSeverity? Severity(AlertSignalV1 signal, AlertSourceOptions source)
	{
		AlertSeverity? Known(IReadOnlyDictionary<string, string> labels)
			=> labels.TryGetValue(source.SeverityLabel, out string? value) && source.SeverityMap.TryGetValue(value, out AlertSeverity severity)
				? severity
				: null;

		return Known(signal.Labels)
			?? signal.Members.Where(member => member.Status == AlertSignalStatusV1.Firing).Max(member => Known(member.Labels))
			?? source.DefaultSeverity;
	}

	private static string? Ticket(AlertSignalV1 signal, AlertSourceOptions source)
	{
		if (source.TicketLabel is not { Length: > 0 } label)
		{
			return null;
		}

		return signal.Members
			.Where(member => member.Status == AlertSignalStatusV1.Firing)
			.Select(member => member.Labels)
			.Prepend(signal.Labels)
			.Select(labels => labels.GetValueOrDefault(label))
			.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value) && value.Length <= MAX_TICKET_LENGTH);
	}

	// Without a fingerprint the labels identify an alert, as they do for the senders that send one.
	private static string Identity(AlertSignalMemberV1 member)
		=> member.Fingerprint
			?? "labels:" + Join(member.Labels.OrderBy(label => label.Key, StringComparer.Ordinal).SelectMany(label => new[] { label.Key, label.Value }));

	private static string DedupKey(string kind, string source, string key)
		=> "alert:" + PayloadText.Hash(Join([kind, source, key]));

	// The length in front of each part keeps two different lists from giving one text.
	private static string Join(IEnumerable<string> parts)
	{
		StringBuilder result = new();
		foreach (string part in parts)
		{
			result.Append(CultureInfo.InvariantCulture, $"{part.Length}:{part}");
		}

		return result.ToString();
	}
}
