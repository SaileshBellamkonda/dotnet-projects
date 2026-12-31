// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Mvc.Formatters;

namespace GoldBull.Lode.AspNetCore.Mvc;

/// <summary>
/// Reads the request body of an MVC action, as the Minimal API binding does.
/// </summary>
[RequiresUnreferencedCode(MvcSupport.NOT_TRIMMABLE)]
[RequiresDynamicCode(MvcSupport.NOT_TRIMMABLE)]
public sealed class LodeInputFormatter : TextInputFormatter
{
	/// <summary>Initializes the formatter.</summary>
	public LodeInputFormatter()
	{
		SupportedMediaTypes.Add(Negotiation.MEDIA_TYPE);
		SupportedMediaTypes.Add("application/*+lode");
		SupportedEncodings.Add(Encoding.UTF8);
	}

	/// <inheritdoc/>
	public override async Task<InputFormatterResult> ReadRequestBodyAsync(InputFormatterContext context, Encoding encoding)
	{
		ArgumentNullException.ThrowIfNull(context);
		LodeRequest read = await LodeRequest.ReadAsync(context.HttpContext, context.ModelType).ConfigureAwait(false);
		if (read.Succeeded)
		{
			return await InputFormatterResult.SuccessAsync(read.Value).ConfigureAwait(false);
		}

		context.HttpContext.Items[MvcSupport.FailureKey] = read.Failure;
		context.ModelState.TryAddModelError(context.ModelName, "The request body was not bound.");
		return await InputFormatterResult.FailureAsync().ConfigureAwait(false);
	}
}
