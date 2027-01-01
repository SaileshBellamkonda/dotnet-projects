// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Represents the command lines that run one failed test again.
/// </summary>
/// <param name="Verify">The command of the <c>agentdotnet</c> tool.</param>
/// <param name="Raw">The same run with <c>dotnet test</c> alone.</param>
public sealed record ReplayCommand(string Verify, string Raw);
