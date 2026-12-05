// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Testing;

/// <summary>
/// Builds the ServiceNow Table API payloads that the tests' stub answers with.
/// </summary>
public static class ServiceNowRows
{
	/// <summary>
	/// Creates the sys_id of the test ticket with a number.
	/// </summary>
	/// <param name="index">The ticket index.</param>
	/// <returns>A 32-character hexadecimal sys_id.</returns>
	public static string SysId(int index) => index.ToString("x32", CultureInfo.InvariantCulture);

	/// <summary>
	/// Creates the ticket number of the test ticket with an index.
	/// </summary>
	/// <param name="index">The ticket index.</param>
	/// <returns>A number such as <c>INC0000007</c>.</returns>
	public static string Number(int index) => $"INC{index.ToString("D7", CultureInfo.InvariantCulture)}";

	/// <summary>
	/// Creates one ticket row, every value a string as the Table API returns it.
	/// </summary>
	/// <param name="index">The ticket index, which fixes its number and sys_id.</param>
	/// <param name="shortDescription">The short description.</param>
	/// <param name="description">The description, or <see langword="null"/> to leave it out.</param>
	/// <returns>The row.</returns>
	public static JsonObject Ticket(int index, string shortDescription, string? description = null)
	{
		JsonObject row = new()
		{
			["number"] = Number(index),
			["sys_id"] = SysId(index),
			["sys_created_on"] = $"2026-10-{(index % 28) + 1:D2} 08:00:00",
			["short_description"] = shortDescription,
			["state"] = "1",
			["assigned_to"] = null,
		};
		if (description is not null)
		{
			row["description"] = description;
		}

		return row;
	}

	/// <summary>
	/// Creates a 200 response with the <c>{"result":[...]}</c> envelope the Table API uses.
	/// </summary>
	/// <param name="rows">The rows.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Result(params IReadOnlyList<JsonObject> rows)
	{
		ArgumentNullException.ThrowIfNull(rows);

		JsonArray array = [];
		foreach (JsonObject row in rows)
		{
			array.Add(row);
		}

		return StubServiceNowHandler.Json(HttpStatusCode.OK, new JsonObject { ["result"] = array }.ToJsonString());
	}
}
