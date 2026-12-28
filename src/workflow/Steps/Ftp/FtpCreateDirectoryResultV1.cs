// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents the result of creating a folder on an FTPS server.</summary>
/// <param name="Created">Whether a folder was created.</param>
public record FtpCreateDirectoryResultV1(bool Created) : BaseResult;
