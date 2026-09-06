// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The removals of secret decoders by scheme that were asked for with <see cref="SecretDecoderBuilderExtensions.RemoveSecretDecoder"/>, applied when the container composes the decoders of a credential domain.
/// </summary>
/// <remarks>
/// <para>
/// The scheme of a decoder that was registered by type is known only once the container has created it, so the call cannot take it out of the service collection. It leaves a removal here instead, which says that the
/// first <c>limit</c> decoders of one place (the decoders registered without a key, or those of one service key) lose the decoders of one scheme. The limit is the number of decoders the place held when the call was
/// made, so a decoder that is added afterwards is not affected: the verbs apply in the order of the calls. One table lives in a service collection, found by looking for its instance among the descriptors, and it is also
/// registered as a singleton so that the container reads it when it composes the decoders.
/// </para>
/// </remarks>
internal sealed class SecretDecoderRemovals
{
	private readonly Lock _gate = new();

	private readonly List<SecretDecoderRemoval> _removals = [];

	/// <summary>Finds the table of a service collection, or creates and registers it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The table of <paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	internal static SecretDecoderRemovals For(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(SecretDecoderRemovals) && descriptor.ImplementationInstance is SecretDecoderRemovals existing)
			{
				return existing;
			}
		}

		SecretDecoderRemovals removals = new();
		services.AddSingleton(removals);
		return removals;
	}

	/// <summary>Notes a removal.</summary>
	/// <param name="place">The service key of the place, or <see langword="null"/> for the decoders registered without a key.</param>
	/// <param name="scheme">The scheme whose decoders go.</param>
	/// <param name="limit">The number of decoders the place held when the removal was asked for; only those can go.</param>
	/// <exception cref="ArgumentNullException"><paramref name="scheme"/> is <see langword="null"/>.</exception>
	internal void Add(string? place, string scheme, int limit)
	{
		ArgumentNullException.ThrowIfNull(scheme);

		lock (_gate)
		{
			_removals.Add(new SecretDecoderRemoval(place, scheme, limit));
		}
	}

	/// <summary>Takes out of the decoders of a place those that a removal names.</summary>
	/// <param name="decoders">The decoders of the place, in registration order.</param>
	/// <param name="place">The service key of the place, or <see langword="null"/> for the decoders registered without a key.</param>
	/// <param name="log">The feature log that receives the information about a removal that no decoder answered to, or <see langword="null"/> for none.</param>
	/// <returns>The decoders that are left, in the same order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decoders"/> is <see langword="null"/>.</exception>
	/// <remarks>The scheme of a decoder that was added by type is known only here, once the container has created it. A removal that took out no decoder is written once as information, as the removal of something that is not there always is.</remarks>
	internal IReadOnlyList<ISecretDecoder> Apply(IEnumerable<ISecretDecoder> decoders, string? place, FeatureLog? log = null)
	{
		ArgumentNullException.ThrowIfNull(decoders);

		SecretDecoderRemoval[] own;
		lock (_gate)
		{
			own = [.. _removals.Where(removal => string.Equals(removal.Place, place, StringComparison.Ordinal))];
		}

		List<ISecretDecoder> kept = [];
		int position = 0;
		foreach (ISecretDecoder decoder in decoders)
		{
			int index = position++;
			bool removed = false;
			foreach (SecretDecoderRemoval removal in own)
			{
				if (index < removal.Limit && string.Equals(decoder.Scheme, removal.Scheme, StringComparison.Ordinal))
				{
					removal.Matched = true;
					removed = true;
				}
			}

			if (!removed)
			{
				kept.Add(decoder);
			}
		}

		if (log is not null)
		{
			lock (_gate)
			{
				foreach (SecretDecoderRemoval removal in own.Where(static removal => !removal.Matched && !removal.Reported))
				{
					removal.Reported = true;
					log.Add(new FeatureFinding(FeatureSeams.SECRET_DECODER, removal.Scheme, place, FeatureSeverity.Information, FeatureOperations.NOTHING_TO_REMOVE, FeatureOwners.CORE));
				}
			}
		}

		return kept;
	}

	// A class and not a record or a structure: nothing generated may print or hash a member of the decoder machinery. A removal holds a service key, a scheme and a count, never a reference or a decoded value.
	private sealed class SecretDecoderRemoval(string? place, string scheme, int limit)
	{
		internal string? Place { get; } = place;

		internal string Scheme { get; } = scheme;

		internal int Limit { get; } = limit;

		internal bool Matched { get; set; }

		internal bool Reported { get; set; }
	}
}
