// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>What a message says about one of its attachments.</summary>
/// <param name="Name">
/// The file name the sender gave, cut at 255 characters, or <see langword="null"/> when there is none. It can hold anything, path separators
/// included: never use it as a path.
/// </param>
/// <param name="MediaType">The media type the sender gave, such as <c>application/pdf</c>.</param>
public record MailboxAttachmentV1(string? Name, string MediaType);
