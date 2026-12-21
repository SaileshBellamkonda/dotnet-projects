// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>The verbs that add, change and remove the endpoint protocols of a credential domain.</summary>
/// <remarks>
/// <para>
/// An endpoint protocol is offered beside the session protocol of the domain, so these verbs select nothing and leave the session protocol as it is; a domain can have any number of them. They record on the
/// <see cref="FeatureSeams.MANAGEMENT_CAPABILITY"/> seam, for the credential domain of the builder, with the key of the protocol, and the domain's <see cref="IDeviceEndpointRegistry"/> lists what they left.
/// </para>
/// <para>
/// A protocol package calls <see cref="AddEndpointProtocol"/> from its own <c>Use...Protocol</c> verb and registers its services itself: these verbs register nothing but the descriptor.
/// </para>
/// </remarks>
public static class EndpointBuilderExtensions
{
	// The key of a finding about a descriptor whose key breaks the grammar: the value itself is not repeated, and a finding needs a name.
	private const string INVALID_KEY = "invalid-key";

	/// <summary>Adds an endpoint protocol to the credential domain of the builder.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="owner">The package that adds the protocol: the full name of its assembly.</param>
	/// <param name="descriptor">The description of the protocol.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/> or <paramref name="descriptor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name; the message never repeats the value.</exception>
	/// <remarks>
	/// <para>
	/// Adding a protocol that the same owner added before changes nothing. Two cases are problems that fail the start of the host: the key was added by another owner, or the descriptor is not valid (every problem of it is reported, and
	/// nothing is added).
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddEndpointProtocol(this INetTillerBuilder builder, string owner, DeviceEndpointDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(descriptor);
		FeatureNames.Require(owner, nameof(owner));

		string key = ProtocolKeys.IsValid(descriptor.Key) ? descriptor.Key : INVALID_KEY;
		if (IsValid(builder, owner, key, descriptor) && FeatureOperations.Add(builder, owner, FeatureSeams.MANAGEMENT_CAPABILITY, key, FeatureScope.Domain))
		{
			builder.Services.AddKeyedSingleton(builder.Name, new DeviceEndpointRegistry.Registration(descriptor));
		}

		return builder;
	}

	/// <summary>Changes settings of an endpoint protocol that the credential domain of the builder has.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="owner">The caller: the full name of its assembly. It is recorded and never a filter.</param>
	/// <param name="key">The key of the protocol, folded to lower case.</param>
	/// <param name="update">The change; it runs once, right away, only when the domain has the protocol.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="key"/> or <paramref name="update"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="key"/> is not the key of a protocol; the message never repeats the value.</exception>
	/// <remarks>
	/// <para>
	/// The update of a protocol that the domain does not have is a problem that fails the start of the host, and so is a change that leaves the descriptor invalid; the descriptor then stays as it was. An exception of
	/// <paramref name="update"/> reaches the caller and nothing is changed.
	/// </para>
	/// </remarks>
	[Experimental("GBNP0003", Message = "Changing a registered endpoint protocol is experimental and may change in a minor release.")]
	public static INetTillerBuilder UpdateEndpointProtocol(this INetTillerBuilder builder, string owner, string key, Action<EndpointProtocolOptions> update)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(update);
		FeatureNames.Require(owner, nameof(owner));
		string name = RequireKey(key);

		if (Find(builder, name) is not (int index, DeviceEndpointDescriptor current))
		{
			FeatureOperations.ReportNothingToUpdate(builder, owner, FeatureSeams.MANAGEMENT_CAPABILITY, name, FeatureScope.Domain);
			return builder;
		}

		EndpointProtocolOptions options = new()
		{
			DefaultCapacity = current.DefaultCapacity,
			LeaseGroup = current.LeaseGroup,
			GuardEveryOperation = current.GuardEveryOperation,
		};
		update(options);
		DeviceEndpointDescriptor changed = current.With(options);
		if (IsValid(builder, owner, name, changed))
		{
			// Replaced in place, so the protocols keep the order they were added in.
			builder.Services[index] = ServiceDescriptor.KeyedSingleton(builder.Name, new DeviceEndpointRegistry.Registration(changed));
			FeatureOperations.RecordUpdated(builder, owner, FeatureSeams.MANAGEMENT_CAPABILITY, name, FeatureScope.Domain);
		}

		return builder;
	}

	/// <summary>Removes an endpoint protocol from the credential domain of the builder, whoever added it.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="key">The key of the protocol, folded to lower case.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="key"/> is not the key of a protocol; the message never repeats the value.</exception>
	/// <remarks>The removal of a protocol that the domain does not have is information and changes nothing. The other domains keep their protocols.</remarks>
	[Experimental("GBNP0003", Message = "Removing a registered endpoint protocol is experimental and may change in a minor release.")]
	public static INetTillerBuilder RemoveEndpointProtocol(this INetTillerBuilder builder, string key)
	{
		ArgumentNullException.ThrowIfNull(builder);
		string name = RequireKey(key);

		if (Find(builder, name) is not (int index, _))
		{
			FeatureOperations.ReportNothingToRemove(builder, FeatureOwners.CORE, FeatureSeams.MANAGEMENT_CAPABILITY, name, FeatureScope.Domain);
			return builder;
		}

		builder.Services.RemoveAt(index);
		FeatureOperations.RecordRemoved(builder, FeatureOwners.CORE, FeatureSeams.MANAGEMENT_CAPABILITY, name, FeatureScope.Domain);
		return builder;
	}

	private static string RequireKey(string key)
	{
		ArgumentNullException.ThrowIfNull(key);

		return ProtocolKeys.Require(ProtocolKeys.Fold(key), nameof(key));
	}

	// Reports every problem of a descriptor as a problem of the feature log, which fails the start of the host, and says whether there was none.
	private static bool IsValid(INetTillerBuilder builder, string owner, string key, DeviceEndpointDescriptor descriptor)
	{
		IReadOnlyList<string> problems = descriptor.Problems();
		foreach (string problem in problems)
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.MANAGEMENT_CAPABILITY, key, problem);
		}

		return problems.Count == 0;
	}

	// The registration of a protocol in the domain of the builder, with its place in the collection, or null when the domain has none of that key.
	private static (int Index, DeviceEndpointDescriptor Descriptor)? Find(INetTillerBuilder builder, string key)
	{
		for (int index = 0; index < builder.Services.Count; index++)
		{
			ServiceDescriptor service = builder.Services[index];
			if (Equals(service.ServiceKey, builder.Name)
				&& (service.IsKeyedService ? service.KeyedImplementationInstance : service.ImplementationInstance) is DeviceEndpointRegistry.Registration registration
				&& string.Equals(registration.Descriptor.Key, key, StringComparison.Ordinal))
			{
				return (index, registration.Descriptor);
			}
		}

		return null;
	}
}
