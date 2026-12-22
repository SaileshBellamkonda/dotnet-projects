// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Registry;

/// <summary>
/// Makes the registry of a client or server from the algorithms registered in the container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 7.1; RFC 9142 sections 1.1 and 3.4.
/// </para>
/// </remarks>
internal static class SshRegistryComposer
{
	// The hash length of SHA-1, whose key exchange methods go last (RFC 9142 section 1.1).
	private const int SHA1_LENGTH = 20;

	/// <summary>Lists the registrations of a contract for a builder, in the order added.</summary>
	/// <typeparam name="T">The contract.</typeparam>
	/// <param name="provider">The container.</param>
	/// <param name="name">The name of the builder, or <see langword="null"/>.</param>
	/// <returns>The items.</returns>
	public static IEnumerable<T> Items<T>(IServiceProvider provider, string? name)
		where T : class =>
		name is null ? provider.GetServices<T>() : provider.GetKeyedServices<T>(name);

	/// <summary>Makes a registry.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="name">The name of the client or server.</param>
	/// <param name="setup">The set-up of the container.</param>
	/// <returns>A registry of its own.</returns>
	public static SshRegistry Compose(IServiceProvider provider, string? name, SshFeatureSetup setup)
	{
		ISshRestriction? restriction = SshRestrictions.Of(Items<ISshRestriction>(provider, name));
		SshRegistry registry = new(restriction);

		Fill(registry.KeyExchanges, Allowed(Items<ISshKeyExchangeAlgorithm>(provider, name), restriction is null ? null : restriction.Narrow).OrderBy(static method => method.Hash.HashLength <= SHA1_LENGTH), static item => item.Name);
		Fill(registry.PublicKeyAlgorithms, Allowed(Items<ISshPublicKeyAlgorithm>(provider, name), restriction is null ? null : restriction.Narrow), static item => item.Name);
		Fill(registry.Ciphers, Allowed(Items<ISshCipherAlgorithm>(provider, name), restriction is null ? null : restriction.Narrow), static item => item.Name);
		Fill(registry.Macs, Allowed(Items<ISshMacAlgorithm>(provider, name), restriction is null ? null : restriction.Narrow), static item => item.Name);
		Fill(registry.Compressions, Allowed(Items<ISshCompressionAlgorithm>(provider, name), restriction is null ? null : restriction.Narrow), static item => item.Name);
		Fill(registry.KeyTypes, Allowed(Items<ISshKeyType>(provider, name), restriction is null ? null : restriction.Narrow), static item => item.Name);

		Reorder(registry.KeyExchanges, setup.Orders(name, SshAlgorithmCategory.KeyExchange));
		Reorder(registry.PublicKeyAlgorithms, setup.Orders(name, SshAlgorithmCategory.HostKey));
		Reorder(registry.Ciphers, setup.Orders(name, SshAlgorithmCategory.Cipher));
		Reorder(registry.Macs, setup.Orders(name, SshAlgorithmCategory.Mac));
		Reorder(registry.Compressions, setup.Orders(name, SshAlgorithmCategory.Compression));

		registry.Seal();

		return registry;
	}

	// What a profile does not allow is left out here; the start-up check reports what an application added of it.
	private static IEnumerable<T> Allowed<T>(IEnumerable<T> items, Func<T, T?>? narrow)
		where T : class =>
		narrow is null ? items : items.Select(narrow).OfType<T>();

	// A refused name or a repeated one is left out here and reported by the start-up check.
	private static void Fill<T>(ISshRegistryList<T> list, IEnumerable<T> items, Func<T, string> nameOf)
		where T : class
	{
		foreach (T item in items)
		{
			string name = nameOf(item);

			if (SshNames.IsValid(name) && !list.TryGet(name, out _))
			{
				list.Add(item);
			}
		}
	}

	private static void Reorder<T>(ISshRegistryList<T> list, IEnumerable<Func<IReadOnlyList<string>, IReadOnlyList<string>>> orders)
		where T : class
	{
		foreach (Func<IReadOnlyList<string>, IReadOnlyList<string>> order in orders)
		{
			int position = 0;

			foreach (string name in order(list.Names).Distinct(StringComparer.Ordinal))
			{
				if (list.TryGet(name, out T? item))
				{
					_ = list.Remove(name);
					list.Insert(position++, item);
				}
			}
		}
	}
}
