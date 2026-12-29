// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Issues, comments, users and apps as the GitHub REST API documentation shows them, cut to the members that the steps read. The account of the
/// connection is <see cref="ME"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitHubItems
{
	public const long ME = 41;

	public const long OTHER = 99;

	public const long APP = 7001;

	public const string KEY = "order-4711";

	/// <summary>The hidden comment that the steps put under a text for a key.</summary>
	public static string Mark(string key = KEY) => $"<!-- {IdempotencyMarker.For(key)} -->";

	/// <summary>The answer of <c>GET /user</c>.</summary>
	public static string Me => """{"login":"octocat","id":41,"type":"User"}""";

	public static JsonObject User(long id, string login = "octocat", string type = "User")
		=> new() { ["login"] = login, ["id"] = id, ["type"] = type };

	public static JsonObject Issue(int number, string? body = null, JsonObject? user = null, long? app = null)
		=> new()
		{
			["number"] = number,
			["html_url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/octocat/Hello-World/issues/{number}"),
			["state"] = "open",
			["title"] = "Found a bug",
			["body"] = body,
			["labels"] = new JsonArray(new JsonObject { ["name"] = "bug" }),
			["user"] = user ?? User(ME),
			["performed_via_github_app"] = app is null ? null : new JsonObject { ["id"] = app.Value },
			["comments"] = 0,
		};

	public static JsonObject Comment(long id, string body, JsonObject? user = null, long? app = null)
		=> new()
		{
			["id"] = id,
			["html_url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/octocat/Hello-World/issues/1#issuecomment-{id}"),
			["body"] = body,
			["user"] = user ?? User(ME),
			["performed_via_github_app"] = app is null ? null : new JsonObject { ["id"] = app.Value },
		};

	public static string List(params JsonObject[] items) => new JsonArray([.. items]).ToJsonString();

	/// <summary>A full page of comments of others, whose ids start at <paramref name="first"/>.</summary>
	public static string CommentPage(int first, int count, params JsonObject[] more)
		=> List([.. Enumerable.Range(first, count - more.Length).Select(static id => Comment(id, "Me too", User(OTHER))), .. more]);

	/// <summary>An issue that says it has this many comments.</summary>
	public static string Commented(int comments)
	{
		JsonObject issue = Issue(1);
		issue["comments"] = comments;
		return issue.ToJsonString();
	}
}
