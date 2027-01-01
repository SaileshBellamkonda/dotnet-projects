// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Makes results that write a value as Lode.
/// </summary>
public static class LodeResults
{
	/// <summary>Makes a result with status 200.</summary>
	/// <typeparam name="T">The declared type of the value.</typeparam>
	/// <param name="value">The value.</param>
	/// <returns>The result.</returns>
	public static LodeResult<T> Ok<T>(T value)
		=> new(value, StatusCodes.Status200OK);

	/// <summary>Makes a result with a status.</summary>
	/// <typeparam name="T">The declared type of the value.</typeparam>
	/// <param name="value">The value.</param>
	/// <param name="statusCode">The status.</param>
	/// <returns>The result.</returns>
	public static LodeResult<T> Create<T>(T value, int statusCode)
		=> new(value, statusCode);
}
