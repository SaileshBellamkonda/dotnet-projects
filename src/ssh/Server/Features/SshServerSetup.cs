// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Middleware;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// What the server verbs registered in one container: one entry for each item, under a service key of its own, so that
/// an item can be withdrawn and the container disposes what its factory made.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshServerSetup
{
	private readonly List<string?> _names = [];
	private readonly List<Item> _items = [];
	private readonly List<(string? Name, SshMiddlewareBlockPlacement Block)> _blocks = [];
	private readonly HashSet<(string? Name, string Key)> _byClass = [];
	private readonly List<(string? Name, SshMiddlewareContextType Context)> _contexts = [];

	public static SshServerSetup? Find(IServiceCollection services) =>
		services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(SshServerSetup) && !descriptor.IsKeyedService)
			?.ImplementationInstance as SshServerSetup;

	public static SshServerSetup ForWriting(IServiceCollection services)
	{
		if (services.IsReadOnly)
		{
			throw new InvalidOperationException("The container is already built, so its features can no longer change.");
		}

		if (Find(services) is { } existing)
		{
			return existing;
		}

		SshServerSetup setup = new();
		services.AddSingleton(setup);
		services.AddSingleton(provider => new SshServerMiddlewarePipelines(setup, provider));

		return setup;
	}

	public bool TryAddName(string? name)
	{
		if (_names.Contains(name))
		{
			return false;
		}

		_names.Add(name);

		return true;
	}

	public void Register<T>(IServiceCollection services, string? name, string seam, string key, T item)
		where T : class
	{
		ItemKey serviceKey = new();
		Add(services, new Item(name, seam, key, typeof(T), serviceKey, ServiceDescriptor.KeyedSingleton(serviceKey, item)));
	}

	public void Register<T>(IServiceCollection services, string? name, string seam, string key, Func<IServiceProvider, T> factory)
		where T : class
	{
		ItemKey serviceKey = new();
		Add(services, new Item(name, seam, key, typeof(T), serviceKey, ServiceDescriptor.KeyedSingleton<T>(serviceKey, (provider, _) =>
			factory(provider) ?? throw new InvalidOperationException($"A factory of {typeof(T).Name} made no item."))));
	}

	public void AddContext(string? name, SshMiddlewareContextType context) => _contexts.Add((name, context));

	public IReadOnlyList<SshMiddlewareContextType> Contexts(string? name) =>
		[.. _contexts.Where(context => context.Name == name).Select(static context => context.Context)];

	public void AddBlock(string? name, SshMiddlewareBlockPlacement block) => _blocks.Add((name, block));

	public IReadOnlyList<SshMiddlewareBlockPlacement> Blocks(string? name) =>
		[.. _blocks.Where(block => block.Name == name).Select(static block => block.Block)];

	/// <summary>Notes that a pipeline builder registered an item by its class.</summary>
	public void NoteByClass(string? name, string key) => _ = _byClass.Add((name, key));

	public bool IsByClass(string? name, string key) => _byClass.Contains((name, key));

	/// <summary>Gets what makes each item of one contract on a seam, in the order they were registered.</summary>
	public IReadOnlyList<(string Key, Func<T> Make)> Factories<T>(IServiceProvider provider, string? name, string seam)
		where T : class =>
		[
			.. _items
				.Where(item => item.Name == name && item.Seam == seam && item.Contract == typeof(T))
				.Select(item => (item.Key, (Func<T>)(() => provider.GetRequiredKeyedService<T>(item.ServiceKey)))),
		];

	/// <summary>Takes out the items of a seam: the one of a key, or every one when the key is <see langword="null"/>.</summary>
	public void Withdraw(IServiceCollection services, string? name, string seam, string? key)
	{
		foreach (Item item in _items.Where(item => item.Name == name && item.Seam == seam && (key is null || item.Key == key)).ToArray())
		{
			_ = services.Remove(item.Descriptor);
			_ = _items.Remove(item);
		}
	}

	/// <summary>Gets the number of items of a seam, without making any of them.</summary>
	public int Count(string? name, string seam) => _items.Count(item => item.Name == name && item.Seam == seam);

	/// <summary>Gets whether any server of the container has an item on a seam, without making one.</summary>
	public bool HasAny(string seam) => _items.Exists(item => item.Seam == seam);

	/// <summary>Gets the items of one contract on a seam, in the order they were registered, each with its key.</summary>
	public IReadOnlyList<(string Key, T Item)> Items<T>(IServiceProvider provider, string? name, string seam)
		where T : class =>
		[
			.. _items
				.Where(item => item.Name == name && item.Seam == seam && item.Contract == typeof(T))
				.Select(item => (item.Key, provider.GetRequiredKeyedService<T>(item.ServiceKey))),
		];

	/// <summary>Gets the item of a seam that takes one, or <see langword="null"/> when none is selected.</summary>
	public T? Selected<T>(IServiceProvider provider, string? name, string seam)
		where T : class =>
		Items<T>(provider, name, seam) is [.., (_, T last)] ? last : null;

	private void Add(IServiceCollection services, Item item)
	{
		services.Add(item.Descriptor);
		_items.Add(item);
	}

	// Its identity is the key, so that no lookup by name finds an item of another kind.
	private sealed class ItemKey;

	private sealed record Item(string? Name, string Seam, string Key, Type Contract, ItemKey ServiceKey, ServiceDescriptor Descriptor);
}
