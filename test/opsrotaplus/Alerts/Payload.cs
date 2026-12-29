// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

internal static class Payload
{
	public static JsonNode Fixture(string name)
		=> JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".json")))!;

	public static JsonObject Object(string name)
		=> Fixture(name).AsObject();

	// An invented version 4 or version 1 envelope with the given members.
	public static JsonObject Envelope(string version, params JsonObject[] alerts)
		=> new()
		{
			["version"] = version,
			["groupKey"] = "{}:{alertname=\"Big\"}",
			["status"] = "firing",
			["orgId"] = 1,
			["commonLabels"] = new JsonObject { ["alertname"] = "Big" },
			["commonAnnotations"] = new JsonObject(),
			["alerts"] = new JsonArray([.. alerts])
		};

	public static JsonObject Member(int index, int annotationLength = 10)
		=> new()
		{
			["status"] = "firing",
			["labels"] = new JsonObject { ["alertname"] = "Big", ["instance"] = "i" + index.ToString(CultureInfo.InvariantCulture) },
			["annotations"] = new JsonObject { ["description"] = new string('d', annotationLength) },
			["startsAt"] = "2026-03-01T10:00:00Z",
			["fingerprint"] = index.ToString("x16", CultureInfo.InvariantCulture)
		};
}
