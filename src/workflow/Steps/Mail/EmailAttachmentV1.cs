// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>One file attached to an email, given either as its content or as a file of the worker.</summary>
/// <param name="FileName">
/// The name the recipient sees. It is required with <paramref name="ContentBase64"/>; with <paramref name="LocalPath"/>, the name of that file is used when it
/// is left out. It is only written into the message and is never used as a path.
/// </param>
/// <param name="ContentType">The media type, such as <c>application/pdf</c>; <c>application/octet-stream</c> when left out.</param>
/// <param name="ContentBase64">The bytes of the attachment in Base64. Set this or <paramref name="LocalPath"/>, not both.</param>
/// <param name="LocalPath">
/// The absolute path of a file on the worker, below one of <see cref="SmtpSettings.AllowedRoots"/>. A worker reads its own disk, so the file has to be there
/// on whichever worker runs the step.
/// </param>
/// <remarks><see cref="SmtpSettings.MaxAttachmentBytes"/> limits the size of all attachments of one message together.</remarks>
public sealed record EmailAttachmentV1(
	string? FileName = null,
	string? ContentType = null,
	string? ContentBase64 = null,
	string? LocalPath = null);
