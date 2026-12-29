// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using GoldBull.OpsRotaPlus.Alerts;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AlertSignalMemberV1))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class IntakeJsonContext : JsonSerializerContext;

/// <summary>
/// Builds the data an alert keeps over the deliveries of its source group.
/// </summary>
/// <remarks>
/// <para>
/// The data has the shape of <see cref="AlertDataV1"/> and two more members, which trimming never removes.
/// <c>latestStartsAt</c> is the latest start of a firing member the source ever named, so that an older resolve can be told
/// from a current one. <c>sourceResolved</c> holds the fingerprint and start time of each member the source resolved, so
/// that a late copy of an earlier firing opens nothing.
/// </para>
/// <para>Every time in it comes from the clock of the sender. No time of this service is compared with one of them.</para>
/// </remarks>
internal static class IntakeAlertData
{
	private const string LATEST_STARTS_AT = "latestStartsAt";
	private const string SOURCE_RESOLVED = "sourceResolved";

	/// <summary>Adds one delivery to the data of an alert.</summary>
	/// <param name="current">The data of the open alert, or <see langword="null"/> for a new one. It is not changed.</param>
	/// <param name="route">The part of the delivery that belongs to the alert.</param>
	/// <param name="maxBytes">The most bytes of the JSON text.</param>
	/// <returns>The new data.</returns>
	public static JsonObject Compose(JsonNode? current, IntakeAlertRouteV1 route, int maxBytes)
	{
		JsonObject? before = current as JsonObject;
		JsonObject incoming = route.Data;

		// By identity, the members of the delivery first. A member with a later start than the delivery holds is newer.
		List<JsonObject> members = [];
		Dictionary<string, int> positions = new(StringComparer.Ordinal);

		foreach (JsonObject member in Objects(incoming["members"]))
		{
			positions[Identity(member)] = members.Count;
			members.Add(member);
		}

		foreach (JsonObject member in Objects(before?["members"]))
		{
			if (!positions.TryGetValue(Identity(member), out int index))
			{
				members.Add(member);
			}
			else if (Time(member["startsAt"]) > Time(members[index]["startsAt"]))
			{
				members[index] = member;
			}
		}

		AlertDataV1 data = new()
		{
			Source = Text(incoming["source"]),
			GroupKey = Text(incoming["groupKey"]),
			Labels = Map(incoming["labels"]),
			Annotations = Map(incoming["annotations"]),
			Members = [.. members.Select(member => member.Deserialize(IntakeJsonContext.Default.AlertSignalMemberV1)!)],
			MemberCount = Math.Max(members.Count, Math.Max(Count(incoming), Count(before))),
			Truncated = Flag(incoming) || Flag(before),
		};

		DateTimeOffset? latest = Latest(before);
		foreach (IntakeMemberV1 member in route.Members)
		{
			if (member.Firing && member.StartsAt is { } start && !(start <= latest))
			{
				latest = start;
			}
		}

		JsonObject extra = [];
		if (latest is { } time)
		{
			extra[LATEST_STARTS_AT] = Format(time);
		}

		JsonArray resolved = Resolved(before, route, maxBytes / 2);
		if (resolved.Count > 0)
		{
			extra[SOURCE_RESOLVED] = resolved;
		}

		// The two members join the data, so their text takes its share of the limit.
		int reserved = extra.Count == 0 ? 0 : Encoding.UTF8.GetByteCount(extra.ToJsonString());
		JsonObject result = data.ToJson(Math.Max(maxBytes - reserved, 1));

		foreach ((string name, JsonNode? value) in extra)
		{
			result[name] = value?.DeepClone();
		}

		return result;
	}

	/// <summary>Tells whether a resolved delivery was made before a member the source named later started.</summary>
	/// <param name="data">The data of the open alert, with the delivery added.</param>
	/// <param name="route">The resolved delivery.</param>
	/// <returns><see langword="true"/> when the delivery does not resolve the alert as it is now.</returns>
	public static bool IsOlderThanTheAlert(JsonNode data, IntakeAlertRouteV1 route)
		=> Latest(data as JsonObject) > ResolvedAt(route);

	/// <summary>Tells whether the data of a resolved alert holds a firing that a resolved delivery does not cover.</summary>
	/// <param name="data">The data of the resolved alert.</param>
	/// <param name="route">The resolved delivery.</param>
	/// <returns><see langword="true"/> when a member that started after the delivery was still firing.</returns>
	/// <remarks>
	/// A later resolve leaves no firing member behind, so a late copy of an earlier one opens nothing. Trimmed data may lack
	/// the member, so there the latest start alone decides.
	/// </remarks>
	public static bool HoldsNewerFiring(JsonNode data, IntakeAlertRouteV1 route)
	{
		JsonObject? alert = data as JsonObject;
		DateTimeOffset? resolvedAt = ResolvedAt(route);

		return IsOlderThanTheAlert(data, route)
			&& (Flag(alert) || Objects(alert?["members"]).Any(member => Text(member["status"]) == "firing" && Time(member["startsAt"]) > resolvedAt));
	}

	private static DateTimeOffset? ResolvedAt(IntakeAlertRouteV1 route) => route.Members.Max(member => member.EndsAt ?? member.StartsAt);

	/// <summary>Tells whether every firing member of a delivery is one the source resolved.</summary>
	/// <param name="resolved">The data of the last resolved alert of the key.</param>
	/// <param name="route">The firing delivery.</param>
	/// <returns><see langword="true"/> when the delivery is a late copy of what was resolved.</returns>
	/// <remarks>A cut delivery, and a member without a start time or a fingerprint, is never taken for a copy.</remarks>
	public static bool WasResolved(JsonNode resolved, IntakeAlertRouteV1 route)
	{
		if (route.Truncated)
		{
			return false;
		}

		HashSet<(string, DateTimeOffset)> marks = [.. Marks(resolved as JsonObject)];
		List<IntakeMemberV1> firing = [.. route.Members.Where(member => member.Firing)];

		return firing.Count > 0
			&& firing.All(member => member is { Fingerprint: { } fingerprint, StartsAt: { } start } && marks.Contains((fingerprint, start)));
	}

	// What the source resolved so far; a resolved delivery adds its members. The oldest go first when there are too many,
	// which can only page once too often.
	private static JsonArray Resolved(JsonObject? before, IntakeAlertRouteV1 route, int maxBytes)
	{
		IEnumerable<(string, DateTimeOffset)> marks = Marks(before);

		if (!route.Firing)
		{
			marks = marks
				.Concat(Objects(before?["members"])
					.Where(member => Text(member["status"]) == "resolved")
					.SelectMany(member => Pair(member["fingerprint"], member["startsAt"])))
				.Concat(route.Members
					.Where(member => member is { Fingerprint: not null, StartsAt: not null })
					.Select(member => (member.Fingerprint!, member.StartsAt!.Value)));
		}

		List<JsonNode> kept = [];
		int size = 0;

		foreach ((string fingerprint, DateTimeOffset start) in marks.Distinct().Reverse())
		{
			JsonObject mark = new() { ["fingerprint"] = fingerprint, ["startsAt"] = Format(start) };
			size += Encoding.UTF8.GetByteCount(mark.ToJsonString()) + 1;

			if (size > maxBytes)
			{
				break;
			}

			kept.Add(mark);
		}

		kept.Reverse();
		return [.. kept];
	}

	private static IEnumerable<(string, DateTimeOffset)> Marks(JsonObject? data)
		=> Objects(data?[SOURCE_RESOLVED]).SelectMany(mark => Pair(mark["fingerprint"], mark["startsAt"]));

	private static IEnumerable<(string, DateTimeOffset)> Pair(JsonNode? fingerprint, JsonNode? startsAt)
	{
		if (fingerprint is not null && Time(startsAt) is { } start)
		{
			yield return (Text(fingerprint), start);
		}
	}

	private static IEnumerable<JsonObject> Objects(JsonNode? array) => array is JsonArray items ? items.OfType<JsonObject>() : [];

	// Without a fingerprint the labels identify a member, as they do for routing.
	private static string Identity(JsonObject member)
		=> member["fingerprint"] is { } fingerprint
			? "fingerprint:" + Text(fingerprint)
			: "labels:" + string.Concat(Map(member["labels"])
				.OrderBy(label => label.Key, StringComparer.Ordinal)
				.Select(label => string.Create(CultureInfo.InvariantCulture, $"{label.Key.Length}:{label.Key}{label.Value.Length}:{label.Value}")));

	private static DateTimeOffset? Latest(JsonObject? data) => Time(data?[LATEST_STARTS_AT]);

	private static string Text(JsonNode? node) => node?.GetValue<string>() ?? string.Empty;

	private static Dictionary<string, string> Map(JsonNode? node) => node?.Deserialize(IntakeJsonContext.Default.DictionaryStringString) ?? [];

	private static int Count(JsonObject? data) => data?["memberCount"]?.GetValue<int>() ?? 0;

	private static bool Flag(JsonObject? data) => data?["truncated"]?.GetValue<bool>() ?? false;

	private static DateTimeOffset? Time(JsonNode? node)
		=> node is JsonValue value && DateTimeOffset.TryParse(value.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time)
			? time
			: null;

	private static string Format(DateTimeOffset time) => time.ToString("O", CultureInfo.InvariantCulture);
}
