// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The result of <c>Sftp/Delete</c>.</summary>
/// <param name="Deleted">Whether something was deleted by this run.</param>
public record SftpDeleteResultV1(bool Deleted) : BaseResult;
