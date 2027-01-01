// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using Microsoft.Build.Locator;

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Registers the MSBuild of the installed SDK before any test touches an MSBuild type.
/// </summary>
internal static class MsBuildRegistration
{
	[ModuleInitializer]
	internal static void Register() => MSBuildLocator.RegisterDefaults();
}
