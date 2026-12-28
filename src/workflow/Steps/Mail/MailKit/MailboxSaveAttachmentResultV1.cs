// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>The file an attachment was written to.</summary>
/// <param name="LocalPath">The full path of the file, with links resolved.</param>
/// <param name="ByteCount">The size of the file.</param>
/// <param name="Sha256">The SHA-256 of the file, in lowercase hexadecimal.</param>
/// <param name="Name">The file name the sender gave, cut at 255 characters, or <see langword="null"/> when there is none. It is not a path to use.</param>
/// <param name="MediaType">The media type the sender gave.</param>
public record MailboxSaveAttachmentResultV1(string LocalPath, long ByteCount, string Sha256, string? Name, string MediaType) : BaseResult;
