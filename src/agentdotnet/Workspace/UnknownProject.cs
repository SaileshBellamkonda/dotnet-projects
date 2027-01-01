// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// A project of which the loaded solution does not hold the whole truth.
/// </summary>
/// <param name="Path">The full path of the project file.</param>
/// <param name="Reason">What is missing.</param>
public sealed record UnknownProject(string Path, string Reason);
