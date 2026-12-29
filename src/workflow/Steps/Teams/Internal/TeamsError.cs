// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Why a request was refused.</summary>
/// <param name="Code">The code of the refusal.</param>
/// <param name="Message">The text of the service.</param>
internal sealed record TeamsError(string? Code, string? Message);
