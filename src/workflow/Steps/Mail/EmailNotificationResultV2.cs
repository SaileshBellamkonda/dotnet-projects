// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>What is known about an email the server accepted.</summary>
/// <param name="MessageId">The <c>Message-ID</c> header of the message as it was sent, angle brackets included.</param>
public record EmailNotificationResultV2(string MessageId) : BaseResult;
