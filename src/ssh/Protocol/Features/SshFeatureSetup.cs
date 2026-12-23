// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The set-up of one container: the feature log, the clients and servers, and what each item registered.
/// </summary>
/// <remarks>
/// <para>
/// It is a singleton instance of the service collection, so that every builder of the container finds the same one.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshFeatureSetup
{
	private readonly List<string?> _names = [];

	private readonly List<Item> _items = [];

	private readonly List<OrderUpdate> _orders = [];

	/// <summary>Gets the feature log.</summary>
	/// <value>One for the container.</value>
	public SshFeatureLog Log { get; } = new();

	/// <summary>Gets the names of the clients and servers added.</summary>
	/// <value><see langword="null"/> for the unnamed one.</value>
	public IReadOnlyList<string?> Names => _names;

	/// <summary>Finds the set-up of a collection.</summary>
	/// <param name="services">The collection.</param>
	/// <returns>The set-up, or <see langword="null"/> when nothing was set up.</returns>
	public static SshFeatureSetup? Find(IServiceCollection services) =>
		services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(SshFeatureSetup) && !descriptor.IsKeyedService)
			?.ImplementationInstance as SshFeatureSetup;

	/// <summary>Gets the set-up of a collection that can still change, and starts it when there is none.</summary>
	/// <param name="services">The collection.</param>
	/// <returns>The set-up, with the catalog and the start-up check registered.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the container is already built.</exception>
	public static SshFeatureSetup ForWriting(IServiceCollection services)
	{
		if (services.IsReadOnly)
		{
			throw new InvalidOperationException("The container is already built, so its features can no longer change.");
		}

		if (Find(services) is { } existing)
		{
			return existing;
		}

		SshFeatureSetup setup = new();
		services.AddSingleton(setup);
		services.AddSingleton<ISshFeatureCatalog>(new SshFeatureCatalog(setup.Log));
		services.AddSingleton<IValidateOptions<SshStartupOptions>>(provider => new SshStartupCheck(setup, provider));
		services.AddOptions<SshStartupOptions>().ValidateOnStart();

		return setup;
	}

	/// <summary>Notes a client or server.</summary>
	/// <param name="name">Its name.</param>
	/// <returns><see langword="false"/> when it was added before.</returns>
	public bool TryAddName(string? name)
	{
		if (_names.Contains(name))
		{
			return false;
		}

		_names.Add(name);

		return true;
	}

	/// <summary>Registers what one item needs.</summary>
	/// <param name="services">The collection.</param>
	/// <param name="seam">The seam of the item.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="domain">The name of its builder, or <see langword="null"/> for the unnamed one and for the container.</param>
	/// <param name="service">What it registers.</param>
	/// <param name="role">The side that takes the item.</param>
	public void Register(IServiceCollection services, string seam, string key, string? domain, SshService service, SshBuilderRole role = SshBuilderRole.Shared)
	{
		ItemRegistrations registrations = new();
		registrations.Record(services, set => set.Add(service.Descriptor));
		_items.Add(new Item(seam, key, domain, role, registrations, service.Resolve));
	}

	/// <summary>Takes out what an item registered.</summary>
	/// <param name="services">The collection.</param>
	/// <param name="seam">The seam of the item.</param>
	/// <param name="key">The key of the item, or <see langword="null"/> for every item of the seam.</param>
	/// <param name="domain">The name of its builder, or <see langword="null"/> for the unnamed one and for the container.</param>
	/// <param name="role">The side that takes it out: items of the other side only stay.</param>
	public void Withdraw(IServiceCollection services, string seam, string? key, string? domain, SshBuilderRole role = SshBuilderRole.Shared)
	{
		foreach (Item item in _items
			.Where(item => item.Seam == seam && item.Domain == domain && (key is null || item.Key == key) && SshFeatureRoles.Overlap(item.Role, role))
			.ToArray())
		{
			item.Registrations.Withdraw(services);
			_ = _items.Remove(item);
		}
	}

	/// <summary>Runs the factories of the items, which run at the latest at start.</summary>
	/// <param name="provider">The container.</param>
	/// <returns>What the settings of a carrier layer were refused for, by the layer that checks them as it is made.</returns>
	public IReadOnlyList<(string Seam, string Text)> ResolveFactories(IServiceProvider provider)
	{
		List<(string, string)> problems = [];

		foreach (Item item in _items)
		{
			try
			{
				item.Resolve?.Invoke(provider);
			}
			catch (ArgumentException exception) when (item.Seam == SshFeatureSeams.CARRIER_LAYER)
			{
				problems.Add((item.Seam, $"A layer cannot be made: {exception.Message}"));
			}
		}

		return problems;
	}

	/// <summary>Notes a change of the order of preference.</summary>
	/// <param name="name">The client or server.</param>
	/// <param name="category">The category.</param>
	/// <param name="order">Gives the new order.</param>
	public void AddOrder(string? name, SshAlgorithmCategory category, Func<IReadOnlyList<string>, IReadOnlyList<string>> order) =>
		_orders.Add(new OrderUpdate(name, category, order));

	/// <summary>Lists the order changes of a category.</summary>
	/// <param name="name">The client or server.</param>
	/// <param name="category">The category.</param>
	/// <returns>The changes in call order.</returns>
	public IEnumerable<Func<IReadOnlyList<string>, IReadOnlyList<string>>> Orders(string? name, SshAlgorithmCategory category) =>
		_orders.Where(update => update.Name == name && update.Category == category).Select(static update => update.Order);

	private sealed class ItemRegistrations : SshFeatureRegistrations;

	private sealed record Item(
		string Seam,
		string Key,
		string? Domain,
		SshBuilderRole Role,
		ItemRegistrations Registrations,
		Action<IServiceProvider>? Resolve);

	private sealed record OrderUpdate(string? Name, SshAlgorithmCategory Category, Func<IReadOnlyList<string>, IReadOnlyList<string>> Order);
}
