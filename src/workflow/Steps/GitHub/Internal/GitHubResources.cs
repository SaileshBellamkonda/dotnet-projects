// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>An account, as GitHub names who made an item.</summary>
/// <param name="Id">The id of the account.</param>
/// <param name="Login">The name of the account.</param>
/// <param name="Type">The kind of account, such as <c>User</c> or <c>Bot</c>.</param>
internal sealed record GitHubUserReply(long Id, string? Login, string? Type);

/// <summary>A GitHub App: the one a connection signs in as, or the one through which an item was made.</summary>
/// <param name="Id">The id of the app.</param>
/// <param name="Slug">The name of the app in addresses, which its bot account carries.</param>
internal sealed record GitHubAppReply(long Id, string? Slug);

/// <summary>A label of an issue.</summary>
/// <param name="Name">The name.</param>
internal sealed record GitHubLabelReply(string? Name);

/// <summary>The members of an issue that the steps read.</summary>
/// <param name="Number">The number in the repository.</param>
/// <param name="HtmlUrl">The address in the browser.</param>
/// <param name="State">The state.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The text.</param>
/// <param name="Labels">The labels.</param>
/// <param name="User">Who made it.</param>
/// <param name="PerformedViaGithubApp">The app through which it was made, where GitHub names one.</param>
/// <param name="PullRequest">Present when the item is a pull request, which GitHub lists with the issues.</param>
/// <param name="Comments">How many comments it has.</param>
internal sealed record GitHubIssueReply(
	long Number,
	string? HtmlUrl,
	string? State,
	string? Title,
	string? Body,
	List<GitHubLabelReply>? Labels,
	GitHubUserReply? User,
	GitHubAppReply? PerformedViaGithubApp,
	JsonElement PullRequest,
	int Comments);

/// <summary>The members of a comment of an issue that the steps read.</summary>
/// <param name="Id">The id.</param>
/// <param name="HtmlUrl">The address in the browser.</param>
/// <param name="Body">The text.</param>
/// <param name="User">Who made it.</param>
/// <param name="PerformedViaGithubApp">The app through which it was made, where GitHub names one.</param>
internal sealed record GitHubCommentReply(long Id, string? HtmlUrl, string? Body, GitHubUserReply? User, GitHubAppReply? PerformedViaGithubApp);

/// <summary>The body of a request that creates an issue.</summary>
/// <param name="Title">The title.</param>
/// <param name="Body">The text, or <see langword="null"/> for none.</param>
/// <param name="Labels">The labels, or <see langword="null"/> for none.</param>
internal sealed record GitHubNewIssue(string Title, string? Body, IReadOnlyList<string>? Labels);

/// <summary>The body of a request that changes an issue; a member that is <see langword="null"/> is left as it is.</summary>
/// <param name="Title">The new title.</param>
/// <param name="State">The new state.</param>
/// <param name="Labels">The new labels.</param>
internal sealed record GitHubIssueChange(string? Title, string? State, IReadOnlyList<string>? Labels);

/// <summary>The body of a request that adds a comment.</summary>
/// <param name="Body">The text.</param>
internal sealed record GitHubNewComment(string Body);
