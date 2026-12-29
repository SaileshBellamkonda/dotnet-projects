// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Work items, comments, query results and the connection data as the Azure DevOps REST API documentation shows them, cut to the members that the
/// steps read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureDevOpsItems
{
	public const string ME = "d291b0c4-a05c-4ea6-8df1-4b41d5f39eff";

	public const string OTHER = "7a0c1f2e-3b4d-4c5e-9f10-2a3b4c5d6e7f";

	public const string KEY = "order-4711";

	/// <summary>What <c>GET _apis/connectionData</c> says about who a connection is.</summary>
	public const string CONNECTION_DATA =
		"""{"authenticatedUser":{"id":"d291b0c4-a05c-4ea6-8df1-4b41d5f39eff","providerDisplayName":"deploy-bot","isActive":true},"instanceId":"0f0f0f0f-0000-4000-8000-000000000000"}""";

	/// <summary>The tag or line that names a key.</summary>
	public static string Mark(string key = KEY) => IdempotencyMarker.For(key);

	public static string Url(long id) => string.Create(CultureInfo.InvariantCulture, $"https://dev.azure.com/fabrikam/web/_workitems/edit/{id}");

	public static JsonObject WorkItem(long id, string? tags = null, string creator = ME, string? description = null, long rev = 1)
	{
		JsonObject fields = new()
		{
			["System.TeamProject"] = "web",
			["System.WorkItemType"] = "Task",
			["System.State"] = "New",
			["System.Title"] = "Found a bug",
			["System.CreatedBy"] = Identity(creator),
		};
		if (tags is not null)
		{
			fields["System.Tags"] = tags;
		}

		if (description is not null)
		{
			fields["System.Description"] = description;
		}

		return new JsonObject
		{
			["id"] = id,
			["rev"] = rev,
			["fields"] = fields,
			["_links"] = new JsonObject { ["html"] = new JsonObject { ["href"] = Url(id) } },
		};
	}

	/// <summary>The answer to a list of work items by their ids.</summary>
	public static string WorkItems(params JsonObject[] items)
		=> new JsonObject { ["count"] = items.Length, ["value"] = new JsonArray([.. items]) }.ToJsonString();

	/// <summary>The answer to a query, which names the work items only.</summary>
	public static string Found(params long[] ids)
		=> new JsonObject
		{
			["queryType"] = "flat",
			["workItems"] = new JsonArray([.. ids.Select(static id => new JsonObject { ["id"] = id })]),
		}.ToJsonString();

	/// <summary>A comment, whose number the documentation shows as <c>commentId</c>.</summary>
	public static JsonObject Comment(long id, string text, string creator = ME)
		=> new() { ["workItemId"] = 7, ["commentId"] = id, ["version"] = 1, ["text"] = text, ["createdBy"] = Identity(creator) };

	/// <summary>One page of the comments of a work item, which names the next page in its body.</summary>
	public static string Comments(string? continuationToken, params JsonObject[] comments)
		=> new JsonObject
		{
			["totalCount"] = comments.Length,
			["count"] = comments.Length,
			["comments"] = new JsonArray([.. comments]),
			["continuationToken"] = continuationToken,
		}.ToJsonString();

	/// <summary>A pull request, which names its project and repository but no address for the browser.</summary>
	public static JsonObject PullRequest(
		long id, string source = "refs/heads/feature/x", string target = "refs/heads/main", bool fromFork = false, string repository = "app")
	{
		JsonObject pullRequest = new()
		{
			["repository"] = new JsonObject { ["id"] = OTHER, ["name"] = repository, ["project"] = new JsonObject { ["name"] = "web" } },
			["pullRequestId"] = id,
			["status"] = "active",
			["title"] = "Fix the bug",
			["isDraft"] = true,
			["sourceRefName"] = source,
			["targetRefName"] = target,
		};
		if (fromFork)
		{
			pullRequest["forkSource"] = new JsonObject { ["name"] = source, ["repository"] = new JsonObject { ["name"] = "app.fork" } };
		}

		return pullRequest;
	}

	/// <summary>A list as Azure DevOps wraps it.</summary>
	public static string List(params JsonObject[] items)
		=> new JsonObject { ["value"] = new JsonArray([.. items]), ["count"] = items.Length }.ToJsonString();

	/// <summary>A text file of a repository, as it was read at a commit.</summary>
	public static JsonObject File(string path, string commitId, string content = "text")
		=> new()
		{
			["objectId"] = "61a86fdaa79e5c6f5fb6e4026508489feb6ed92c",
			["gitObjectType"] = "blob",
			["commitId"] = commitId,
			["path"] = path,
			["content"] = content,
			["contentMetadata"] = new JsonObject { ["encoding"] = 65001, ["contentType"] = "text/plain" },
		};

	public static JsonObject Ref(string name, string objectId) => new() { ["name"] = name, ["objectId"] = objectId };

	/// <summary>A thread of a pull request with its first comment.</summary>
	public static JsonObject Thread(long id, string content, string author = ME, bool isDeleted = false)
		=> new()
		{
			["id"] = id,
			["isDeleted"] = isDeleted,
			["comments"] = new JsonArray(new JsonObject { ["id"] = 1, ["content"] = content, ["author"] = Identity(author) }),
		};

	private static JsonObject Identity(string id) => new() { ["id"] = id, ["displayName"] = "deploy-bot" };
}
