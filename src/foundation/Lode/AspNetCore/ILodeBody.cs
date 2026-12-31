// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// What the filter of an endpoint asks a bound body.
/// </summary>
internal interface ILodeBody
{
	/// <summary>Gets the response that answers the request in place of the handler.</summary>
	/// <value>The response, or <see langword="null"/> when the body was bound.</value>
	IResult? Failure { get; }
}
