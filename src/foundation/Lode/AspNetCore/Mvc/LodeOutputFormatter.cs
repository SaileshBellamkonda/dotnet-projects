// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Mvc.Formatters;

namespace GoldBull.Lode.AspNetCore.Mvc;

/// <summary>
/// Writes the response of an MVC action as Lode.
/// </summary>
[RequiresUnreferencedCode(MvcSupport.NOT_TRIMMABLE)]
[RequiresDynamicCode(MvcSupport.NOT_TRIMMABLE)]
public sealed class LodeOutputFormatter : TextOutputFormatter
{
	/// <summary>Initializes the formatter.</summary>
	public LodeOutputFormatter()
	{
		SupportedMediaTypes.Add(Negotiation.MEDIA_TYPE);
		SupportedMediaTypes.Add("application/*+lode");
		SupportedEncodings.Add(Encoding.UTF8);
	}

	/// <inheritdoc/>
	public override bool CanWriteResult(OutputFormatterCanWriteContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		return context.ObjectType is { } type
			&& LodeAspNetCoreOptions.For(context.HttpContext).SerializerContexts.Any(c => c.GetTypeInfo(type) is not null)
			&& base.CanWriteResult(context);
	}

	/// <inheritdoc/>
	public override Task WriteResponseBodyAsync(OutputFormatterWriteContext context, Encoding selectedEncoding)
	{
		ArgumentNullException.ThrowIfNull(context);
		// CanWriteResult accepted the response only with a type.
		Type type = context.ObjectType!;
		ReadOnlyMemory<byte> body = LodeResponse.Text(context.Object, type, LodeAspNetCoreOptions.For(context.HttpContext).ContextOf(type));
		return LodeResponse.WriteAsync(context.HttpContext, body);
	}
}
