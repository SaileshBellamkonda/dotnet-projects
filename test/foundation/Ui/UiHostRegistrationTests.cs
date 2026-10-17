// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui;

/// <summary>
/// Covers what a host registers: modules through <c>AddUiModule</c>, and the check that nothing is missing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UiHostRegistrationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryModule_IsRegisteredUnderAnIdOfItsOwn()
	{
		Assembly assembly = typeof(UiHostRegistrationTests).Assembly;
		ServiceCollection services = new();
		UiModule first = new("first", assembly);
		UiModule second = new("second", assembly);

		services.AddUiModule(first).AddUiModule(second);

		Assert.Throws<InvalidOperationException>(() => services.AddUiModule(new UiModule("first", assembly)));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal([first, second], provider.GetServices<UiModule>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHostThatSuppliesNothing_IsToldEverythingThatIsMissing()
	{
		ServiceCollection services = new();
		AddApi(services);
		using ServiceProvider provider = services.BuildServiceProvider();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.VerifyUiHost());

		Assert.Contains(nameof(AuthenticationStateProvider), error.Message, StringComparison.Ordinal);
		Assert.Contains("AddLumeo", error.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(IApiCredentialProvider), error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AFailure_AlsoNamesWhatTheCheckCannotSee()
	{
		ServiceCollection services = new();
		services.AddUiModule(new UiModule("orders", typeof(UiHostRegistrationTests).Assembly) { StyleSheets = ["_content/Contoso.Orders/orders.css"] });
		using ServiceProvider provider = services.BuildServiceProvider();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.VerifyUiHost());

		Assert.Contains("authentication state cascaded", error.Message, StringComparison.Ordinal);
		Assert.Contains("OverlayProvider and ToastProvider", error.Message, StringComparison.Ordinal);
		Assert.Contains("_content/Lumeo/css/lumeo.css", error.Message, StringComparison.Ordinal);
		Assert.Contains("MapStaticAssets", error.Message, StringComparison.Ordinal);
		Assert.Contains("_content/GoldBull.Ui/ui.css, _content/Contoso.Orders/orders.css", error.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(UiModuleAssemblies), error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACompleteHost_PassesWithoutAnyServiceBeingCreated()
	{
		ServiceCollection services = new();
		AddApi(services);
		services.AddLumeo();
		services.AddScoped<AuthenticationStateProvider>(static _ => throw new NotSupportedException());
		services.AddScoped<IApiCredentialProvider>(static _ => throw new NotSupportedException());
		using ServiceProvider provider = services.BuildServiceProvider();

		Exception? error = Record.Exception(() => provider.VerifyUiHost());

		Assert.Null(error);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHostWithoutDownstreamApis_NeedsNoCredentialProvider()
	{
		ServiceCollection services = new();
		services.AddLumeo();
		services.AddScoped<AuthenticationStateProvider>(static _ => throw new NotSupportedException());
		using ServiceProvider provider = services.BuildServiceProvider();

		Exception? error = Record.Exception(() => provider.VerifyUiHost());

		Assert.Null(error);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TwoPagesThatAnswerOneRoute_AreNamedWithTheRoute()
	{
		using ServiceProvider provider = CompleteHost(Module("first", typeof(ProbePage), "/orders/{id}"), Module("second", typeof(OtherProbePage), "/orders/{Id}"));

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.VerifyUiHost());

		Assert.Contains("ProbePageRoute", error.Message, StringComparison.Ordinal);
		Assert.Contains("OtherProbePageRoute", error.Message, StringComparison.Ordinal);
		Assert.Contains("/orders/{}", error.Message, StringComparison.Ordinal);
		// Nothing else is missing, so the message does not claim it.
		Assert.DoesNotContain("Missing", error.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("/orders/{id}", "/ORDERS/{name}")]
	[InlineData("/orders/{id:int}", "/orders/{name?}")]
	[InlineData("/orders/{id}/", "/orders/{name}")]
	[InlineData("/orders/{*rest}", "/orders/{**path}")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoutesThatDifferOnlyInParametersCaseOrSlashes_AreOneRoute(string first, string second)
	{
		using ServiceProvider provider = CompleteHost(Module("first", typeof(ProbePage), first), Module("second", typeof(OtherProbePage), second));

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.VerifyUiHost());

		Assert.Contains("ProbePageRoute", error.Message, StringComparison.Ordinal);
		Assert.Contains("OtherProbePageRoute", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACatchAllAndASingleSegment_AreNotTheSameRoute()
	{
		using ServiceProvider provider = CompleteHost(Module("first", typeof(ProbePage), "/orders/{*path}"), Module("second", typeof(OtherProbePage), "/orders/{path}"));

		Exception? error = Record.Exception(() => provider.VerifyUiHost());

		Assert.Null(error);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void APageOfTheHost_AgainstAPageOfAModule_IsNamedToo()
	{
		// The probe-not-found page of this assembly answers /probe-not-found.
		using ServiceProvider provider = CompleteHost(Module("module", typeof(OtherProbePage), "/probe-not-found"));

		Assert.Null(Record.Exception(() => provider.VerifyUiHost()));
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.VerifyUiHost(typeof(UiHostRegistrationTests).Assembly));

		Assert.Contains(nameof(ProbeNotFoundPage), error.Message, StringComparison.Ordinal);
		Assert.Contains("OtherProbePageRoute", error.Message, StringComparison.Ordinal);
		Assert.Contains("/probe-not-found", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TwoModulesOverOneAssembly_AreNotADuplicate()
	{
		Assembly shared = UiRouteAssemblies.Build("Contoso.Shared", [new UiPageRoute(typeof(ProbePage), "/orders/{id}")]);
		using ServiceProvider provider = CompleteHost(new UiModule("first", shared), new UiModule("second", shared));

		Assert.Null(Record.Exception(() => provider.VerifyUiHost()));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ADuplicateRoute_IsReportedWithWhatElseIsMissing()
	{
		ServiceCollection services = new();
		services.AddUiModule(Module("first", typeof(ProbePage), "/orders/{id}"));
		services.AddUiModule(Module("second", typeof(OtherProbePage), "/orders/{Id}"));
		using ServiceProvider provider = services.BuildServiceProvider();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.VerifyUiHost());

		Assert.Contains(nameof(AuthenticationStateProvider), error.Message, StringComparison.Ordinal);
		Assert.Contains("AddLumeo", error.Message, StringComparison.Ordinal);
		Assert.Contains("ProbePageRoute", error.Message, StringComparison.Ordinal);
		Assert.Contains("OtherProbePageRoute", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACompleteHostWithModulesOfDistinctRoutes_Passes()
	{
		using ServiceProvider provider = CompleteHost(Module("first", typeof(ProbePage), "/orders/{id}"), Module("second", typeof(OtherProbePage), "/customers/{id}"));

		Assert.Null(Record.Exception(() => provider.VerifyUiHost(typeof(UiHostRegistrationTests).Assembly)));
	}

	// Each module gets an assembly of its own, named by the module, so that the pages of two modules can share a template.
	[SuppressMessage("Usage", "IL2026", Justification = "The tests build the assemblies of the module under test.")]
	[SuppressMessage("Usage", "IL3050", Justification = "The tests build the assemblies of the module under test.")]
	private static UiModule Module(string id, Type page, string template)
		=> new(id, UiRouteAssemblies.Build($"Contoso.{id}", [new UiPageRoute(page, template)]));

	private static ServiceProvider CompleteHost(params UiModule[] modules)
	{
		ServiceCollection services = new();
		services.AddLumeo();
		services.AddScoped<AuthenticationStateProvider>(static _ => throw new NotSupportedException());

		foreach (UiModule module in modules)
		{
			services.AddUiModule(module);
		}

		return services.BuildServiceProvider();
	}

	private static void AddApi(ServiceCollection services)
		=> services.AddUiApiClient(
			new UiDownstreamApi("orders") { ServerBaseAddress = new Uri("https://orders.test/") },
			static (http, _) => new Client(http));

	private sealed record Client(HttpClient Http);
}
