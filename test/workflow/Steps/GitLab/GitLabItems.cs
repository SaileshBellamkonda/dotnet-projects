// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Nodes;

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>Issues, notes and users as the GitLab REST API documentation shows them, cut to the members that the steps read.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitLabItems
{
	public const long ME = 41;

	public const long OTHER = 99;

	public const string KEY = "order-4711";

	/// <summary>The comment that names a key in the text of an item.</summary>
	public static string Mark(string key = KEY) => $"<!-- {IdempotencyMarker.For(key)} -->";

	/// <summary>The user that <c>GET /user</c> answers with.</summary>
	public static string Me => """{"id":41,"username":"deploy-bot","name":"Deploy","state":"active"}""";

	public static JsonObject Issue(long iid, string? description = null, long author = ME)
		=> new()
		{
			["id"] = iid + 1000,
			["iid"] = iid,
			["web_url"] = string.Create(CultureInfo.InvariantCulture, $"https://gitlab.com/group/project/-/issues/{iid}"),
			["state"] = "opened",
			["title"] = "Found a bug",
			["description"] = description,
			["labels"] = new JsonArray("bug"),
			["author"] = new JsonObject { ["id"] = author, ["username"] = "deploy-bot" },
		};

	public static JsonObject Note(long id, string body, long author = ME, bool system = false)
		=> new()
		{
			["id"] = id,
			["body"] = body,
			["system"] = system,
			["author"] = new JsonObject { ["id"] = author, ["username"] = "deploy-bot" },
		};

	public static string List(params JsonObject[] items) => new JsonArray([.. items]).ToJsonString();
}
