// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// How a request body is read: a <c>%schema</c> directive is never resolved and is reported as ignored, and the reader
/// gets no resolver and no host function.
/// </summary>
internal static class SchemaDirectivePolicy
{
	/// <summary>Makes the options of a data-profile read.</summary>
	/// <param name="options">The options of the endpoint.</param>
	/// <returns>The options of the reader.</returns>
	public static LodeReaderOptions Data(LodeAspNetCoreOptions options)
		=> new() { Limits = options.Limits, Lenient = options.Lenient, IgnoresSchema = true };

	/// <summary>Makes the options of a full-profile read.</summary>
	/// <param name="options">The options of the endpoint.</param>
	/// <returns>The options of the evaluator.</returns>
	public static LodeEvaluationOptions Full(LodeAspNetCoreOptions options)
		=> new() { Limits = options.Limits, Lenient = options.Lenient, IgnoresSchema = true };
}
