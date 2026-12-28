// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The result of <c>Sftp/CreateDirectory</c>.</summary>
/// <param name="Created">Whether a folder was created by this run.</param>
public record SftpCreateDirectoryResultV1(bool Created) : BaseResult;
