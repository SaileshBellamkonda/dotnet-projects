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
