// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents the result of a delete on an FTPS server.</summary>
/// <param name="Deleted">Whether something was deleted.</param>
public record FtpDeleteResultV1(bool Deleted) : BaseResult;
