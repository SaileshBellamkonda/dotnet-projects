// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Marks the Teams callback route, the only one the scheme of the bot answers on.</summary>
internal sealed class TeamsChatEndpointMarker
{
	/// <summary>The one instance.</summary>
	public static readonly TeamsChatEndpointMarker Instance = new();

	private TeamsChatEndpointMarker()
	{
	}
}
