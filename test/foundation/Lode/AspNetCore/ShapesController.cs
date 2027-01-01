// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// The controller that the formatter tests call.
/// </summary>
[ApiController]
[Route("shapes")]
public sealed class ShapesController : ControllerBase
{
	/// <summary>Answers with what was bound.</summary>
	/// <param name="drawing">The body.</param>
	/// <returns>The body.</returns>
	[HttpPost]
	public ActionResult<Drawing> Post(Drawing drawing)
		=> Ok(drawing);
}
