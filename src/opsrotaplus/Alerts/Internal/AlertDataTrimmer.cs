// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.OpsRotaPlus.Alerts.Internal;

// Cuts the data of an alert until it fits, in the order that loses the least for the person who is paged.
internal static class AlertDataTrimmer
{
	public static void Trim(JsonObject data, int maxBytes)
	{
		data["truncated"] = true;
		JsonArray members = data["members"]!.AsArray();

		int size = Size(data);
		for (int index = members.Count - 1; index >= 0 && size > maxBytes; index--)
		{
			JsonObject member = members[index]!.AsObject();
			size -= Size(member["annotations"]!) - "{}".Length;
			member["annotations"] = new JsonObject();
		}

		// Resolved members go before firing ones, each from the end of the list.
		size = Size(data);
		foreach (bool resolvedOnly in (ReadOnlySpan<bool>)[true, false])
		{
			for (int index = members.Count - 1; index >= 0 && size > maxBytes; index--)
			{
				if (!resolvedOnly || members[index]!["status"]!.GetValue<string>() == "resolved")
				{
					// The comma goes with the member.
					size -= Size(members[index]!) + 1;
					members.RemoveAt(index);
				}
			}
		}

		DropLongest(data, "annotations", maxBytes);
		DropLongest(data, "labels", maxBytes);

		// Only the group key is left that can be long.
		string key = data["groupKey"]!.GetValue<string>();
		while (key.Length > 0 && Size(data) > maxBytes)
		{
			bool cut = false;
			key = PayloadText.Cut(key, key.Length / 2, ref cut);
			data["groupKey"] = key;
		}
	}

	private static void DropLongest(JsonObject data, string name, int maxBytes)
	{
		JsonObject map = data[name]!.AsObject();
		int size = Size(data);

		foreach (string key in map.OrderByDescending(entry => Size(entry.Value!)).Select(entry => entry.Key).ToList())
		{
			if (size <= maxBytes)
			{
				return;
			}

			map.Remove(key);
			size = Size(data);
		}
	}

	// Measured as the alert service measures it.
	public static int Size(JsonNode node)
		=> Encoding.UTF8.GetByteCount(node.ToJsonString());
}
