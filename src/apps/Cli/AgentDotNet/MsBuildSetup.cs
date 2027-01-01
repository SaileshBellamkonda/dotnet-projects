// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Build.Locator;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Registers the MSBuild of the installed SDK, which the tool does not carry.
/// </summary>
internal static class MsBuildSetup
{
	private static readonly Lock _gate = new();

	/// <summary>
	/// Registers MSBuild once, before any type of it loads.
	/// </summary>
	/// <remarks>
	/// Without an SDK nothing is registered; a check then reports that the projects could not be loaded.
	/// </remarks>
	public static void Register()
	{
		lock (_gate)
		{
			if (MSBuildLocator.IsRegistered || !MSBuildLocator.CanRegister)
			{
				return;
			}

			try
			{
				_ = MSBuildLocator.RegisterDefaults();
			}
			catch (InvalidOperationException)
			{
			}
		}
	}
}
