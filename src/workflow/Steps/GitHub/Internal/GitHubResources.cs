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

/// <summary>One side of a pull request.</summary>
/// <param name="Label">The owner and the branch, as <c>owner:branch</c>.</param>
/// <param name="Ref">The branch.</param>
internal sealed record GitHubBranchReply(string? Label, string? Ref);

/// <summary>The members of a pull request that the steps read.</summary>
/// <param name="Number">The number in the repository.</param>
/// <param name="HtmlUrl">The address in the browser.</param>
/// <param name="State">The state.</param>
/// <param name="Title">The title.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="Merged">Whether it is merged. A list of pull requests does not say it.</param>
/// <param name="MergedAt">When it was merged.</param>
/// <param name="Head">The branch with the changes.</param>
/// <param name="Base">The branch that the changes go into.</param>
internal sealed record GitHubPullReply(
	long Number,
	string? HtmlUrl,
	string? State,
	string? Title,
	bool Draft,
	bool? Merged,
	string? MergedAt,
	GitHubBranchReply? Head,
	GitHubBranchReply? Base);

/// <summary>The body of a request that opens a pull request.</summary>
/// <param name="Title">The title.</param>
/// <param name="Head">The branch with the changes.</param>
/// <param name="Base">The branch that the changes go into.</param>
/// <param name="Body">The text, or <see langword="null"/> for none.</param>
/// <param name="Draft">Whether it is a draft.</param>
internal sealed record GitHubNewPull(string Title, string Head, string Base, string? Body, bool Draft);

/// <summary>The members of a file, or of another entry of a repository, that the steps read.</summary>
/// <param name="Type">The kind of entry, such as <c>file</c> or <c>symlink</c>.</param>
/// <param name="Path">The path in the repository.</param>
/// <param name="Sha">The hash of the content.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Encoding">How <paramref name="Content"/> is written: <c>base64</c>, or <c>none</c> for a file too large to be given.</param>
/// <param name="Content">The content.</param>
internal sealed record GitHubContentReply(string? Type, string? Path, string? Sha, long Size, string? Encoding, string? Content);

/// <summary>The body of a request that writes a file.</summary>
/// <param name="Message">The message of the commit.</param>
/// <param name="Content">The content as base64.</param>
/// <param name="Branch">The branch, or <see langword="null"/> for the default one.</param>
/// <param name="Sha">The hash of the file that is replaced, or <see langword="null"/> for a new file.</param>
internal sealed record GitHubNewContent(string Message, string Content, string? Branch, string? Sha);

/// <summary>A commit that wrote a file.</summary>
/// <param name="Sha">The hash of the commit.</param>
internal sealed record GitHubCommitReply(string? Sha);

/// <summary>The answer to writing a file.</summary>
/// <param name="Content">The file as written.</param>
/// <param name="Commit">The commit that wrote it.</param>
internal sealed record GitHubWrittenReply(GitHubContentReply? Content, GitHubCommitReply? Commit);

/// <summary>The body of a request that starts a workflow.</summary>
/// <param name="Ref">The branch or tag to run on.</param>
/// <param name="Inputs">The inputs of the workflow, or <see langword="null"/> for none.</param>
/// <param name="ReturnRunDetails">Asks for an answer that names the run; without it GitHub answers with nothing.</param>
internal sealed record GitHubNewDispatch(string Ref, IReadOnlyDictionary<string, string>? Inputs, bool ReturnRunDetails);

/// <summary>The answer to starting a workflow.</summary>
/// <param name="WorkflowRunId">The id of the run.</param>
/// <param name="HtmlUrl">The address of the run in the browser.</param>
internal sealed record GitHubDispatchReply(long? WorkflowRunId, string? HtmlUrl);

/// <summary>The members of a workflow run that the steps read.</summary>
/// <param name="Id">The id.</param>
/// <param name="HtmlUrl">The address in the browser.</param>
/// <param name="Status">Where the run is, such as <c>queued</c> or <c>completed</c>.</param>
/// <param name="Conclusion">How it ended, once it has.</param>
internal sealed record GitHubRunReply(long Id, string? HtmlUrl, string? Status, string? Conclusion);
