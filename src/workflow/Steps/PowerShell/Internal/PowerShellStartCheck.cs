// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Holds the check that the host registered the connection services; the options system needs a type to hang it on.</summary>
internal sealed class PowerShellStartCheck;

/// <summary>Records that the tester of a connection type is registered, so that a second registration adds none.</summary>
/// <param name="Type">The connection type.</param>
internal sealed record PowerShellTesterRegistration(string Type);
