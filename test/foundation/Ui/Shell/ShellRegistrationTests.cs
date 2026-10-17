// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo.Services;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers what a host's registration of the shell takes from the configuration, and the browser half of a host.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellRegistrationTests
{
	[Theory]
	[InlineData(null, typeof(InteractiveServerRenderMode))]
	[InlineData("Server", typeof(InteractiveServerRenderMode))]
	[InlineData("WebAssembly", typeof(InteractiveWebAssemblyRenderMode))]
	public void TheConfiguredRenderMode_IsTheShells(string? configured, Type expected)
	{
		ServiceCollection services = Configured(UiRenderModeSetting.KEY, configured);
		services.AddUiShell();

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.IsType(expected, provider.GetRequiredService<IOptions<UiShellOptions>>().Value.RenderMode);
	}

	// The layout is drawn with Lumeo alone, so the registration brings no other component library.
	[Fact]
	public void TheRegisteredServices_ComeFromNoOtherComponentLibrary()
	{
		ServiceCollection services = new();
		services.AddUiShell();

		IEnumerable<string> namespaces = services
			.SelectMany(static service => new[] { service.ServiceType, service.IsKeyedService ? service.KeyedImplementationType : service.ImplementationType })
			.Select(static type => type?.Namespace)
			.OfType<string>();

		Assert.All(namespaces, static name => Assert.True(
			name.StartsWith("Lumeo", StringComparison.Ordinal)
				|| name.StartsWith("GoldBull.", StringComparison.Ordinal)
				|| name.StartsWith("Microsoft.", StringComparison.Ordinal)
				|| name.StartsWith("System", StringComparison.Ordinal),
			name));
	}

	[Fact]
	public void ARenderModeSetInCode_WinsOverTheConfiguredOne()
	{
		ServiceCollection services = Configured(UiRenderModeSetting.KEY, "WebAssembly");
		services.AddUiShell(static options => options.RenderMode = RenderMode.InteractiveAuto);

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.IsType<InteractiveAutoRenderMode>(provider.GetRequiredService<IOptions<UiShellOptions>>().Value.RenderMode);
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData("True", true)]
	[InlineData("false", false)]
	public void TheFontService_IsOffUnlessConfiguredOn(string? configured, bool expected)
	{
		ServiceCollection services = Configured("Ui:UseFontCdn", configured);
		services.AddUiShell();

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(expected, provider.GetRequiredService<IOptions<UiShellOptions>>().Value.UseFontCdn);
	}

	[Fact]
	public void AFontServiceSettingSetInCode_WinsOverTheConfiguredOne()
	{
		ServiceCollection services = Configured("Ui:UseFontCdn", "false");
		services.AddUiShell(static options => options.UseFontCdn = true);

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.True(provider.GetRequiredService<IOptions<UiShellOptions>>().Value.UseFontCdn);
	}

	[Fact]
	public void AConfiguredFontServiceSettingThatIsNeitherTrueNorFalse_IsRefused()
	{
		ServiceCollection services = Configured("Ui:UseFontCdn", "off");
		services.AddUiShell();

		using ServiceProvider provider = services.BuildServiceProvider();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IOptions<UiShellOptions>>().Value);
		Assert.Contains("Ui:UseFontCdn", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TheBrowserHalf_SuppliesTheSignInActionsAndTheCredentialOfApiCalls()
	{
		ServiceCollection services = new();

		services.AddUiShell().AddUiShellWebAssembly();

		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IUiSignInActions));
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IApiCredentialProvider));
	}

	[Theory]
	[InlineData(typeof(IOverlayService))]
	[InlineData(typeof(IToastService))]
	[InlineData(typeof(IThemeService))]
	[InlineData(typeof(IUiPreferenceStore))]
	public void TheShell_RegistersTheServicesOfItsComponents(Type service)
	{
		ServiceCollection services = new();

		services.AddUiShell();

		Assert.Contains(services, descriptor => descriptor.ServiceType == service);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AStoreOfTheHost_TakesThePlaceOfTheDefaultOne(bool registeredAfterTheShell)
	{
		ServiceCollection services = new();
		OwnPreferenceStore own = new();

		if (!registeredAfterTheShell)
		{
			services.AddScoped<IUiPreferenceStore>(_ => own);
		}

		services.AddUiShell();

		if (registeredAfterTheShell)
		{
			services.AddScoped<IUiPreferenceStore>(_ => own);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope scope = provider.CreateScope();

		Assert.Same(own, scope.ServiceProvider.GetRequiredService<IUiPreferenceStore>());
	}

	private static ServiceCollection Configured(string key, string? value)
	{
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
			.AddInMemoryCollection([new KeyValuePair<string, string?>(key, value)])
			.Build());

		return services;
	}

	private sealed class OwnPreferenceStore : IUiPreferenceStore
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
