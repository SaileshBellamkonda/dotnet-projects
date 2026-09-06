// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Extension methods that add structured output parsers to a NetTiller registration, take them away again, and set the bounds of the chain they join.
/// </summary>
/// <remarks>
/// <para>
/// A parser registered here joins the <see cref="StructuredOutputParserChain"/> of the credential domain of the builder, which a consumer of structured output resolves from the container (for the default
/// domain <c>StructuredOutputParserChain</c>, for a keyed one <c>[FromKeyedServices("key")] StructuredOutputParserChain</c>). Core ships the chain and the adapter of the <see cref="ICliOutputParser"/>
/// of the domain; a parser package adds itself with a call of its own, which uses this extension.
/// </para>
/// <para>
/// <b>Scope.</b> A parser belongs to the credential domain of the builder (the default builder is the default domain, and its parsers join the chain of every domain). <see cref="AddStructuredOutputParser{T}"/> and
/// <see cref="RemoveStructuredOutputParser{T}"/> record themselves in the feature log (<see cref="FeatureCatalog"/>) on the structured-parser seam for that domain, under the owner of NetTiller.Core, with the name of the parser type
/// as the key. The bounds of the chain belong to the whole container: <see cref="UpdateStructuredParseLimits"/> records an update of the key <c>parse-limits</c> with the container scope.
/// </para>
/// </remarks>
public static class NetTillerStructuredParserBuilderExtensions
{
	/// <summary>The key under which an update of the bounds of the structured parser chain is recorded.</summary>
	internal const string PARSE_LIMITS = "parse-limits";

	/// <summary>Adds <typeparamref name="T"/> to the structured parsers of this credential domain.</summary>
	/// <typeparam name="T">The parser implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The parser is registered once: adding the same implementation again for the same domain changes nothing. A keyed builder registers the parser for its service key, so it joins the chain of that
	/// domain only; the default builder registers it without a key, and it joins the chain of every domain. The position of the parser in the chain is its
	/// <see cref="IStructuredOutputParser.Priority"/>, not the order of registration (equal priorities keep the order of registration). Unlike <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/>,
	/// this method adds to the chain and replaces nothing.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddStructuredOutputParser<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IStructuredOutputParser
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (!FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.STRUCTURED_PARSER, FeatureOperations.KeyOf(builder, FeatureSeams.STRUCTURED_PARSER, typeof(T)), FeatureScope.Domain))
		{
			return builder;
		}

		if (builder.Name is null)
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IStructuredOutputParser, T>());
		}
		else
		{
			builder.Services.TryAddEnumerable(ServiceDescriptor.KeyedSingleton<IStructuredOutputParser, T>(builder.Name));
		}

		return builder;
	}

	/// <summary>Removes <typeparamref name="T"/> from the structured parsers of this credential domain.</summary>
	/// <typeparam name="T">The parser implementation.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Every registration of the parser type for the service key of the builder is removed, whoever made it: the default builder removes the parser from the chain of every domain, a keyed builder from the chain of its own
	/// domain only. Removing a parser that is not there is information, not a problem. The other parsers keep their priorities and their order.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder RemoveStructuredOutputParser<T>(this INetTillerBuilder builder)
		where T : class, IStructuredOutputParser
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = SinkRegistrations.RemoveAll(builder.Services, typeof(IStructuredOutputParser), builder.Name, typeof(T));
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.STRUCTURED_PARSER, FeatureOperations.KeyOf(builder, FeatureSeams.STRUCTURED_PARSER, typeof(T)), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Changes the bounds of the structured parser chains of the container.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="update">Receives the bounds in force and returns the new bounds, typically with a <see langword="with"/> expression: <c>limits =&gt; limits with { MaxInputLength = 1_000_000 }</c>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="update"/> is <see langword="null"/>, or <paramref name="update"/> returns <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the whole container.</b> The chain of every credential domain reads one <see cref="StructuredParseLimits"/> from the container when it is first resolved, so a call from the builder of a credential domain is
	/// information that it applies to every domain, and a call after the first resolution is not seen. The bounds in force are the instance that was registered for <see cref="StructuredParseLimits"/> (by an earlier call
	/// or by the host), or the defaults when none was registered or when it was registered with a factory, which cannot be read; the result replaces that registration. The calls apply in order, each to the result of
	/// the one before.
	/// </para>
	/// <para>
	/// The bounds are always there, so the call is never a problem. It is recorded as an update of the key <c>parse-limits</c> on the structured-parser seam.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UpdateStructuredParseLimits(this INetTillerBuilder builder, Func<StructuredParseLimits, StructuredParseLimits> update)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(update);

		StructuredParseLimits current = builder.Services.LastOrDefault(static descriptor => descriptor.ServiceType == typeof(StructuredParseLimits) && !descriptor.IsKeyedService)?.ImplementationInstance as StructuredParseLimits ?? new StructuredParseLimits();
		StructuredParseLimits updated = update(current);
		ArgumentNullException.ThrowIfNull(updated, nameof(update));

		_ = builder.Services.RemoveAll<StructuredParseLimits>();
		_ = builder.Services.AddSingleton(updated);
		FeatureOperations.UpdateBuiltIn(builder, FeatureOwners.CORE, FeatureSeams.STRUCTURED_PARSER, PARSE_LIMITS, FeatureScope.Container);
		return builder;
	}
}
