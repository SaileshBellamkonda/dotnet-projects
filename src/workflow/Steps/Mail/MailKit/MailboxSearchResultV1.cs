// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>The messages a search found.</summary>
/// <param name="UidValidity">
/// The UID validity of the folder. Give it with a UID to read the message: the server changes it when the UIDs of the folder no longer name the same messages.
/// </param>
/// <param name="Uids">The UIDs of the matching messages, the newest first.</param>
/// <param name="Truncated">Whether more messages match than <paramref name="Uids"/> holds.</param>
public record MailboxSearchResultV1(uint UidValidity, IReadOnlyList<uint> Uids, bool Truncated) : BaseResult;
