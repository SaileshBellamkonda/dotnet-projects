// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>What a move did.</summary>
/// <param name="AlreadyDone">Whether the folder no longer held the message, so that nothing was moved.</param>
/// <param name="DestinationUid">The UID of the message in the destination, or <see langword="null"/> when the server does not say.</param>
/// <param name="DestinationUidValidity">The UID validity of the destination, or <see langword="null"/> when the server does not say.</param>
public record MailboxMoveResultV1(bool AlreadyDone, uint? DestinationUid, uint? DestinationUidValidity) : BaseResult;
