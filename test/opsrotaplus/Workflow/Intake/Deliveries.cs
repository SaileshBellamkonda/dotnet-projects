// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Builds invented Alertmanager version 4 bodies. The fields are those the sender documents for its webhook.
/// </summary>
internal static class Deliveries
{
	public const string HOOK = "alertmanager";

	/// <summary>A time of the sender's clock, far behind the clock of the test.</summary>
	public static readonly DateTimeOffset Start = new(2001, 3, 1, 10, 0, 0, TimeSpan.Zero);

	public static JsonObject Member(
		string fingerprint,
		bool firing = true,
		DateTimeOffset? startsAt = null,
		bool noStart = false,
		string severity = "critical",
		string team = "web",
		string? description = null)
	{
		DateTimeOffset start = startsAt ?? Start;
		JsonObject member = new()
		{
			["status"] = firing ? "firing" : "resolved",
			["labels"] = new JsonObject { ["alertname"] = "DiskFull", ["severity"] = severity, ["team"] = team, ["instance"] = fingerprint },
			["annotations"] = new JsonObject { ["description"] = description ?? "The disk is full." },
			["endsAt"] = firing ? "0001-01-01T00:00:00Z" : start.AddMinutes(30).ToString("O", CultureInfo.InvariantCulture),
			["fingerprint"] = fingerprint,
		};

		if (!noStart)
		{
			member["startsAt"] = start.ToString("O", CultureInfo.InvariantCulture);
		}

		return member;
	}

	public static JsonObject Group(params JsonObject[] members) => Group(0, members);

	public static JsonObject Group(int truncatedAlerts, params JsonObject[] members)
		=> new()
		{
			["version"] = "4",
			["groupKey"] = "{}:{alertname=\"DiskFull\"}",
			["truncatedAlerts"] = truncatedAlerts,
			["status"] = members.Any(member => member["status"]!.GetValue<string>() == "firing") ? "firing" : "resolved",
			["commonLabels"] = new JsonObject { ["alertname"] = "DiskFull" },
			["commonAnnotations"] = new JsonObject(),
			["alerts"] = new JsonArray([.. members.Select(member => (JsonNode)member.DeepClone())]),
		};
}
