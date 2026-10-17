// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Browser;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Ui;

/// <summary>
/// Covers which preference store a host gets: the default of the kit, unless it registers its own.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiPreferencesRegistrationTests : BunitContext
{
	[Fact]
	public void AHostWithModules_HasTheDefaultStore()
	{
		IServiceCollection services = Host().AddUiModule(Module("first")).AddUiModule(Module("second"));

		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IUiPreferenceStore));
		Assert.IsType<UiBrowserPreferenceStore>(Resolve(services));
	}

	[Fact]
	public void ABrowserApplicationThatSignsInThroughItsHost_HasTheDefaultStore()
		=> Assert.IsType<UiBrowserPreferenceStore>(Resolve(Host().AddUiBrowserSignIn()));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AStoreOfTheHost_IsUsedWhicheverIsAddedFirst(bool hostFirst)
	{
		IServiceCollection services = Host();

		if (hostFirst)
		{
			services.AddScoped<IUiPreferenceStore, HostStore>().AddUiModule(Module("first")).AddUiBrowserSignIn();
		}
		else
		{
			services.AddUiModule(Module("first")).AddUiBrowserSignIn().AddScoped<IUiPreferenceStore, HostStore>();
		}

		Assert.IsType<HostStore>(Resolve(services));
	}

	[Fact]
	public void EveryScope_HasAStoreOfItsOwn()
	{
		using ServiceProvider provider = Host().AddUiPreferences().BuildServiceProvider(validateScopes: true);
		using IServiceScope first = provider.CreateScope();
		using IServiceScope second = provider.CreateScope();

		IUiPreferenceStore store = first.ServiceProvider.GetRequiredService<IUiPreferenceStore>();

		Assert.Same(store, first.ServiceProvider.GetRequiredService<IUiPreferenceStore>());
		Assert.NotSame(store, second.ServiceProvider.GetRequiredService<IUiPreferenceStore>());
	}

	private static UiModule Module(string id) => new(id, typeof(UiPreferencesRegistrationTests).Assembly);

	private static IUiPreferenceStore Resolve(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = provider.CreateScope();

		return scope.ServiceProvider.GetRequiredService<IUiPreferenceStore>();
	}

	private ServiceCollection Host()
	{
		ServiceCollection services = new();
		services.AddSingleton<IJSRuntime>(JSInterop.JSRuntime);
		return services;
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
	private sealed class HostStore : IUiPreferenceStore
	{
		public event EventHandler<UiPreferenceChangedEventArgs>? Changed
		{
			add { }
			remove { }
		}

		public ValueTask<T?> GetAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default) => ValueTask.FromResult<T?>(default);

		public ValueTask SetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask RemoveAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}
}
