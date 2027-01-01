// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// How an application reads Lode request bodies and writes Lode responses.
/// </summary>
public sealed class LodeAspNetCoreOptions
{
	/// <summary>Gets or sets the profile under which request bodies are read.</summary>
	/// <value>The default is <see cref="LodeProfile.Data"/>. The full profile is for senders that are trusted.</value>
	public LodeProfile Profile { get; set; }

	/// <summary>Gets or sets the limits of a request body.</summary>
	/// <value>The default is <see cref="LodeLimits.Request"/>.</value>
	public LodeLimits Limits { get; set; } = LodeLimits.Request;

	/// <summary>
	/// Gets or sets a value indicating whether a request body may be larger, or hold more values, than
	/// <see cref="LodeLimits.Request"/> allows.
	/// </summary>
	/// <value>
	/// The default is <see langword="false"/>: <see cref="LodeLimits.MaxDocumentBytes"/> and <see cref="LodeLimits.MaxNodes"/>
	/// of <see cref="Limits"/> are lowered to the request defaults when they are higher.
	/// </value>
	public bool AllowLargerRequests { get; set; }

	/// <summary>Gets or sets a value indicating whether a newer minor version of Lode is accepted.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool Lenient { get; set; }

	/// <summary>Gets or sets a value indicating whether a tag that no registry holds is refused before binding.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool RejectUnknownTags { get; set; }

	/// <summary>Gets or sets a value indicating whether problem details repeat the input in excerpts.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool IncludeDiagnosticExcerpts { get; set; }

	/// <summary>Gets the contexts that hold the serializer metadata; the first that holds a type serves it.</summary>
	/// <value>The contexts.</value>
	public IList<LodeSerializerContext> SerializerContexts { get; private init; } = [];

	/// <summary>Gets the media types with the suffix <c>+lode</c> that an <c>Accept</c> header may name for a response.</summary>
	/// <value>The media types.</value>
	public IList<string> MediaTypes { get; private init; } = [];

	internal LodeAspNetCoreOptions Copy()
		=> new()
		{
			Profile = Profile,
			Limits = Limits,
			Lenient = Lenient,
			AllowLargerRequests = AllowLargerRequests,
			RejectUnknownTags = RejectUnknownTags,
			IncludeDiagnosticExcerpts = IncludeDiagnosticExcerpts,
			SerializerContexts = [.. SerializerContexts],
			MediaTypes = [.. MediaTypes],
		};

	// The options of the application, with what the endpoint changes.
	internal static LodeAspNetCoreOptions For(HttpContext context)
	{
		LodeAspNetCoreOptions options = context.RequestServices.GetService<LodeAspNetCoreOptions>()
			?? throw new InvalidOperationException("Lode is not registered. Call AddLode on the service collection.");
		IReadOnlyList<LodeEndpointOptions>? changes = context.GetEndpoint()?.Metadata.GetOrderedMetadata<LodeEndpointOptions>();
		if (changes is { Count: > 0 })
		{
			options = options.Copy();
			foreach (LodeEndpointOptions change in changes)
			{
				change.Configure(options);
			}
		}

		return options.Capped();
	}

	// Limits made from the general defaults would raise the two that a request sets lower, without the program meaning to.
	private LodeAspNetCoreOptions Capped()
	{
		LodeLimits request = LodeLimits.Request;
		if (AllowLargerRequests || (Limits.MaxDocumentBytes <= request.MaxDocumentBytes && Limits.MaxNodes <= request.MaxNodes))
		{
			return this;
		}

		LodeAspNetCoreOptions capped = Copy();
		capped.Limits = Limits with
		{
			MaxDocumentBytes = Math.Min(Limits.MaxDocumentBytes, request.MaxDocumentBytes),
			MaxNodes = Math.Min(Limits.MaxNodes, request.MaxNodes),
		};
		return capped;
	}

	internal LodeSerializerContext ContextOf(Type type)
		=> SerializerContexts.FirstOrDefault(c => c.GetTypeInfo(type) is not null)
			?? throw new InvalidOperationException($"No serializer context registered with AddLode holds metadata for '{type}'.");
}
