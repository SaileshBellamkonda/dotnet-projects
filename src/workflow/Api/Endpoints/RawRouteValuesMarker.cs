// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Marks the endpoints whose route values <see cref="RawRouteValuesPolicy"/> takes from the raw request target.
/// </summary>
/// <remarks>
/// Added once to each route group of the API with <c>WithMetadata</c>, so that a route added to a group is covered
/// without anyone remembering to. A host's own routes carry no marker and are never touched.
/// </remarks>
internal sealed class RawRouteValuesMarker
{
	/// <summary>The one marker every marked endpoint carries.</summary>
	public static readonly RawRouteValuesMarker Instance = new();

	private RawRouteValuesMarker()
	{
	}
}
