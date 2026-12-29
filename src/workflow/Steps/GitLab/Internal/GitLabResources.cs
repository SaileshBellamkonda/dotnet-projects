// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>A user, as GitLab names itself and who made an item. A project or group access token is a user of its own.</summary>
/// <param name="Id">The id of the user.</param>
/// <param name="Username">The name of the user.</param>
internal sealed record GitLabUserReply(long Id, string? Username);

/// <summary>The members of an issue that the steps read.</summary>
/// <param name="Iid">The number in the project.</param>
/// <param name="WebUrl">The address in the browser.</param>
/// <param name="State">The state.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The text.</param>
/// <param name="Labels">The labels.</param>
/// <param name="Author">Who made it.</param>
internal sealed record GitLabIssueReply(
	long Iid,
	string? WebUrl,
	string? State,
	string? Title,
	string? Description,
	List<string?>? Labels,
	GitLabUserReply? Author);

/// <summary>The members of a note that the steps read.</summary>
/// <param name="Id">The id.</param>
/// <param name="Body">The text.</param>
/// <param name="Author">Who made it.</param>
/// <param name="System">Whether GitLab wrote it, such as for a change of the labels.</param>
internal sealed record GitLabNoteReply(long Id, string? Body, GitLabUserReply? Author, bool System);

/// <summary>The body of a request that creates an issue.</summary>
/// <param name="Title">The title.</param>
/// <param name="Description">The text, or <see langword="null"/> for none.</param>
/// <param name="Labels">The labels with commas between them, or <see langword="null"/> for none.</param>
internal sealed record GitLabNewIssue(string Title, string? Description, string? Labels);

/// <summary>The body of a request that changes an issue; a member that is <see langword="null"/> is left as it is.</summary>
/// <param name="Title">The new title.</param>
/// <param name="StateEvent">The change of the state: <c>close</c> or <c>reopen</c>.</param>
/// <param name="Labels">The new labels with commas between them; empty removes all.</param>
internal sealed record GitLabIssueChange(string? Title, string? StateEvent, string? Labels);

/// <summary>The body of a request that adds a note.</summary>
/// <param name="Body">The text.</param>
internal sealed record GitLabNewNote(string Body);

/// <summary>The members of a merge request that the steps read.</summary>
/// <param name="Iid">The number in the project.</param>
/// <param name="WebUrl">The address in the browser.</param>
/// <param name="State">The state.</param>
/// <param name="Title">The title.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="SourceBranch">The branch with the changes.</param>
/// <param name="TargetBranch">The branch that the changes go into.</param>
/// <param name="SourceProjectId">The project of the source branch, which for a fork is another one.</param>
/// <param name="TargetProjectId">The project of the target branch.</param>
internal sealed record GitLabMergeReply(
	long Iid,
	string? WebUrl,
	string? State,
	string? Title,
	bool Draft,
	string? SourceBranch,
	string? TargetBranch,
	long SourceProjectId,
	long TargetProjectId);

/// <summary>The body of a request that opens a merge request.</summary>
/// <param name="Title">The title.</param>
/// <param name="SourceBranch">The branch with the changes.</param>
/// <param name="TargetBranch">The branch that the changes go into.</param>
/// <param name="Description">The text, or <see langword="null"/> for none.</param>
internal sealed record GitLabNewMerge(string Title, string SourceBranch, string TargetBranch, string? Description);

/// <summary>The members of a file of a repository that the steps read.</summary>
/// <param name="FilePath">The path in the repository.</param>
/// <param name="LastCommitId">The last commit that changed the file.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Encoding">How <paramref name="Content"/> is written, which is <c>base64</c>.</param>
/// <param name="Content">The content.</param>
internal sealed record GitLabFileReply(string? FilePath, string? LastCommitId, long Size, string? Encoding, string? Content);

/// <summary>One change of a commit.</summary>
/// <param name="Action"><c>create</c> or <c>update</c>.</param>
/// <param name="FilePath">The path of the file.</param>
/// <param name="Content">The content.</param>
/// <param name="Encoding">How <paramref name="Content"/> is written.</param>
/// <param name="LastCommitId">The last commit that the changed file is expected to have, or <see langword="null"/> for a new file.</param>
internal sealed record GitLabCommitAction(string Action, string FilePath, string Content, string Encoding, string? LastCommitId);

/// <summary>The body of a request that makes a commit.</summary>
/// <param name="Branch">The branch that gets the commit.</param>
/// <param name="CommitMessage">The message.</param>
/// <param name="Actions">The changes.</param>
internal sealed record GitLabNewCommit(string Branch, string CommitMessage, IReadOnlyList<GitLabCommitAction> Actions);

/// <summary>A commit that was made.</summary>
/// <param name="Id">The hash of the commit.</param>
internal sealed record GitLabCommitReply(string? Id);

/// <summary>A variable of a pipeline.</summary>
/// <param name="Key">The name.</param>
/// <param name="Value">The value.</param>
internal sealed record GitLabVariable(string Key, string Value);

/// <summary>The body of a request that starts a pipeline.</summary>
/// <param name="Ref">The branch or tag to run on.</param>
/// <param name="Variables">The variables, or <see langword="null"/> for none.</param>
internal sealed record GitLabNewPipeline(string Ref, IReadOnlyList<GitLabVariable>? Variables);

/// <summary>The members of a pipeline that the steps read.</summary>
/// <param name="Id">The id.</param>
/// <param name="WebUrl">The address in the browser.</param>
/// <param name="Status">Where the pipeline is.</param>
internal sealed record GitLabPipelineReply(long Id, string? WebUrl, string? Status);
