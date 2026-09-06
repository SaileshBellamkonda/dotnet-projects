// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Extension methods that let a plugin (or the host) register the decoders that turn a secret reference in a credential into the secret.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>, like the other methods that customize a registration. See <see cref="ISecretDecoder"/> for the form of a reference, the contract
/// of a decoder and what the client does with its answer.
/// </para>
/// <para>
/// <b>Domains.</b> A decoder added through the default builder is registered without a key and serves every credential domain. One added through a keyed builder is registered for that key and serves that domain only, so
/// the identity of a vault does not leak from one domain into another. The two merge, as the structured output parsers do: the decoders of a domain are its own and the shared ones, and when both have a decoder for one scheme the
/// one of the domain wins, which is how a domain uses a vault of its own under a scheme the others share.
/// </para>
/// <para>
/// <b>One decoder for each scheme.</b> Two decoders for one scheme in the same place (both shared, or both of one domain) are not settled by the order they were added in: they are reported, with fixed text, when the options of NetTiller
/// are validated (<c>ValidateOnStart</c> fails the start of the host, otherwise the first use of the client fails with an <see cref="OptionsValidationException"/>), together with the other problems of the features and of the
/// plugins, and until then neither of them answers. A scheme that breaks the grammar is reported the same way.
/// </para>
/// <para>
/// <b>The feature log.</b> Each implementation is recorded once for each builder, under the owner of NetTiller.Core and the name of its type: for the whole container when the default builder adds it, and for the credential
/// domain of a keyed builder otherwise. The catalog shows the decoders that way. The check of the schemes stays with <see cref="Connections.SecretDecoderValidator"/>, which can read a scheme only once the container has
/// created the decoder.
/// </para>
/// <para>
/// <b>Removing.</b> <see cref="RemoveSecretDecoder"/> removes the decoders of a scheme from the place of the builder, the shared decoders for the default builder and those of the domain for a keyed one. The removal applies to
/// the decoders that were registered before it, in the order of the calls, so a decoder for the scheme that is added afterwards is kept.
/// </para>
/// </remarks>
public static class SecretDecoderBuilderExtensions
{
	/// <summary>Adds <typeparamref name="T"/> to the secret decoders of this credential domain.</summary>
	/// <typeparam name="T">The decoder implementation; it is created by the container as a singleton, so it must be safe for concurrent calls.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The default builder registers the decoder for every credential domain, a keyed builder for its own domain only. A type is registered once for each of the two: adding the same implementation again changes nothing, so a verb of a package that
	/// is called once for each credential domain registers its decoder once for each. The decoder is created when the options of NetTiller are validated or the client is created, so its constructor must not read those
	/// options. See <see cref="SecretDecoderBuilderExtensions"/> for the rules of the domains and of one decoder for each scheme.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddSecretDecoder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, ISecretDecoder
	{
		ArgumentNullException.ThrowIfNull(builder);

		AddValidator(builder.Services);
		if (Holds(builder.Services, builder.Name, typeof(T), instance: null))
		{
			return builder;
		}

		if (builder.Name is null)
		{
			builder.Services.AddSingleton<ISecretDecoder, T>();
		}
		else
		{
			builder.Services.AddKeyedSingleton<ISecretDecoder, T>(builder.Name);
		}

		RecordDecoder(builder, typeof(T));
		return builder;
	}

	/// <summary>Adds an instance to the secret decoders of this credential domain.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="decoder">The decoder; it is used as a singleton, so it must be safe for concurrent calls, and the container does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="decoder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The domains are those of <see cref="AddSecretDecoder{T}"/>. Adding the same instance again changes nothing. Unlike the registration by type, two instances of one type are both registered, because instances of one type
	/// differ by their configuration (a decoder for each of two vaults); give each its own <see cref="ISecretDecoder.Scheme"/>, since two decoders for one scheme in one place are reported. See
	/// <see cref="SecretDecoderBuilderExtensions"/> for the rules of the domains and of one decoder for each scheme.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddSecretDecoder(this INetTillerBuilder builder, ISecretDecoder decoder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(decoder);

		AddValidator(builder.Services);
		if (Holds(builder.Services, builder.Name, type: null, decoder))
		{
			return builder;
		}

		if (builder.Name is null)
		{
			builder.Services.AddSingleton(decoder);
		}
		else
		{
			builder.Services.AddKeyedSingleton(builder.Name, decoder);
		}

		RecordDecoder(builder, decoder.GetType());
		return builder;
	}

	/// <summary>Removes the secret decoders of a scheme from this credential domain, or from every domain for the default builder.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="scheme">The scheme whose decoders go: 1 to 32 characters, a lower-case letter, then lower-case letters, digits or hyphens.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="scheme"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="scheme"/> is not a valid scheme; the message does not repeat it.</exception>
	/// <remarks>
	/// <para>
	/// <b>Domains.</b> The default builder removes the decoders that were registered without a key, which serve every credential domain; a keyed builder removes the decoders that were registered for its key, so a shared
	/// decoder of the same scheme serves that domain again. The removal covers the decoders that were registered before the call, in the order of the calls, and a decoder that is added afterwards is kept.
	/// </para>
	/// <para>
	/// <b>Scheme.</b> The scheme of a decoder that was registered by type is known only once the container has created it, so the removal is applied when the container composes the decoders of a domain, to the decoders of
	/// the place that were registered before the call. The feature log records the removal under the scheme as the key; it removes the entry of a decoder from the catalog only for a decoder that was added as an instance,
	/// whose scheme is known at once, because the catalog names a decoder that was added by type by its type. Removing a scheme that no decoder of the place can have is information, not a problem; when the place holds a
	/// decoder that was added by type, the information is written once the container has created the decoders and none of them answered to the scheme.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder RemoveSecretDecoder(this INetTillerBuilder builder, string scheme)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(scheme);
		if (!SecretDecoders.IsValidScheme(scheme))
		{
			throw new ArgumentException("The scheme of a secret decoder has 1 to 32 characters: a lower-case letter, then lower-case letters, digits or hyphens.", nameof(scheme));
		}

		FeatureScope scope = builder.Name is null ? FeatureScope.Container : FeatureScope.Domain;
		List<ServiceDescriptor> place = [.. builder.Services.Where(descriptor => IsInPlace(descriptor, builder.Name))];
		bool undecided = place.Exists(static descriptor => InstanceOf(descriptor) is null);
		List<Type> named = [.. place.Select(InstanceOf).OfType<ISecretDecoder>().Where(decoder => string.Equals(decoder.Scheme, scheme, StringComparison.Ordinal)).Select(static decoder => decoder.GetType()).Distinct()];
		if (named.Count == 0 && !undecided)
		{
			FeatureOperations.ReportNothingToRemove(builder, FeatureOwners.CORE, FeatureSeams.SECRET_DECODER, scheme, scope);
			return builder;
		}

		SecretDecoderRemovals.For(builder.Services).Add(builder.Name, scheme, place.Count);
		foreach (Type type in named.Where(type => !place.Exists(descriptor => HeldType(descriptor) == type && !(InstanceOf(descriptor) is ISecretDecoder other && string.Equals(other.Scheme, scheme, StringComparison.Ordinal)))))
		{
			_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.SECRET_DECODER, FeatureOperations.KeyOf(builder, FeatureSeams.SECRET_DECODER, type), scope);
		}

		FeatureOperations.RecordRemoved(builder, FeatureOwners.CORE, FeatureSeams.SECRET_DECODER, scheme, scope);
		return builder;
	}

	// The decoders of a place are those registered without a key for the default builder, and those registered for its key for a keyed one.
	private static bool IsInPlace(ServiceDescriptor descriptor, string? key) =>
		descriptor.ServiceType == typeof(ISecretDecoder) && descriptor.IsKeyedService == (key is not null) && (key is null || string.Equals(descriptor.ServiceKey as string, key, StringComparison.Ordinal));

	private static object? InstanceOf(ServiceDescriptor descriptor) => descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance;

	private static Type? HeldType(ServiceDescriptor descriptor) => InstanceOf(descriptor)?.GetType() ?? (descriptor.IsKeyedService ? descriptor.KeyedImplementationType : descriptor.ImplementationType);

	// The decoder is recorded under the name of its type: the scheme of a decoder that is registered by type is known only once the container has created it, and SecretDecoderValidator judges the schemes then. A decoder
	// that the default builder adds serves every credential domain, so it is a feature of the whole container; one that a keyed builder adds is a feature of that domain.
	private static void RecordDecoder(INetTillerBuilder builder, Type decoderType) =>
		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.SECRET_DECODER, FeatureOperations.KeyOf(builder, FeatureSeams.SECRET_DECODER, decoderType), builder.Name is null ? FeatureScope.Container : FeatureScope.Domain);

	private static void AddValidator(IServiceCollection services) =>
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerOptions>, SecretDecoderValidator>());

	// A decoder is held when the key already has the same type registered by type, or the same instance registered by reference. TryAddEnumerable would not do: it ignores the key and collapses instances of one type.
	private static bool Holds(IServiceCollection services, string? key, Type? type, ISecretDecoder? instance)
	{
		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType != typeof(ISecretDecoder) || descriptor.IsKeyedService != (key is not null))
			{
				continue;
			}

			if (key is not null && !string.Equals(descriptor.ServiceKey as string, key, StringComparison.Ordinal))
			{
				continue;
			}

			Type? registeredType = descriptor.IsKeyedService ? descriptor.KeyedImplementationType : descriptor.ImplementationType;
			object? registeredInstance = descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance;
			if ((type is not null && registeredType == type) || (instance is not null && ReferenceEquals(registeredInstance, instance)))
			{
				return true;
			}
		}

		return false;
	}
}
