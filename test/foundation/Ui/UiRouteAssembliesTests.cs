// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui;

/// <summary>
/// Covers the assemblies of routable classes built at start-up: that a real router binds the parameters of their
/// templates, that one description is built once, that two bases in one process stay apart, and what is refused.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "IL2026", Justification = "The tests build the assemblies of the module under test.")]
[SuppressMessage("Usage", "IL3050", Justification = "The tests build the assemblies of the module under test.")]
public sealed class UiRouteAssembliesTests : BunitContext
{
	private const string PREFIX = "GoldBull.Ui.Tests.Routes";

	private static readonly RenderFragment<RouteData> _found = static routeData => builder =>
	{
		builder.OpenComponent<RouteView>(0);
		builder.AddComponentParameter(1, nameof(RouteView.RouteData), routeData);
		builder.CloseComponent();
	};

	[Fact]
	public void TheRouter_BindsACatchAllAndAHubParameter()
	{
		Assembly routes = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/ops/wf/hubs/{Hub}/instances/{*Rest}")]);

		IRenderedComponent<Router> cut = RenderRoute("ops/wf/hubs/orders/instances/a/b/c", routes);

		Assert.Equal("hub=orders;rest=a/b/c", cut.Find("span").TextContent);
	}

	[Theory]
	[InlineData("ops/wf/hubs/a%20b/instances/x%2Fy", "hub=a b;rest=x/y")]
	[InlineData("ops/wf/hubs/a%2Fb/instances/x%20y%2Fz", "hub=a/b;rest=x y/z")]
	[InlineData("ops/wf/hubs/100%25/instances/a%23b%3Fc", "hub=100%;rest=a#b?c")]
	public void TheRouter_DecodesWhatTheAddressEscapes(string address, string expected)
	{
		Assembly routes = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/ops/wf/hubs/{Hub}/instances/{*Rest}")]);

		IRenderedComponent<Router> cut = RenderRoute(address, routes);

		Assert.Equal(expected, cut.Find("span").TextContent);
	}

	[Fact]
	public void APageWithSeveralTemplates_AnswersEachOfThem()
	{
		Assembly routes = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/multi/{Hub}/{*Rest}", "/other/{Hub}/{*Rest}")]);

		Assert.Equal("hub=a;rest=b", RenderRoute("multi/a/b", routes).Find("span").TextContent);
		Assert.Equal("hub=c;rest=d", RenderRoute("other/c/d", routes).Find("span").TextContent);
	}

	[Fact]
	public void TheGeneratedType_DerivesFromThePageAndRepeatsEachRoute()
	{
		Assembly routes = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/one/{Hub}", "/two/{Hub}")]);

		Type generated = Assert.Single(routes.GetExportedTypes());

		Assert.Equal($"{PREFIX}.{nameof(ProbePage)}Route", generated.FullName);
		Assert.True(generated.IsSealed);
		Assert.Equal(typeof(ProbePage), generated.BaseType);
		Assert.Equal(["/one/{Hub}", "/two/{Hub}"], generated.GetCustomAttributes<RouteAttribute>(inherit: false).Select(static route => route.Template).Order());
		Assert.IsAssignableFrom<ProbePage>(Activator.CreateInstance(generated));
	}

	[Fact]
	public void TheGeneratedType_InheritsTheAuthorizeAttributeOfThePage()
	{
		Assembly routes = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/guarded/{Hub}")]);

		Type generated = Assert.Single(routes.GetExportedTypes());

		IAuthorizeData data = Assert.Single(generated.GetCustomAttributes(inherit: true).OfType<IAuthorizeData>());
		Assert.Equal("probe-role", data.Roles);
	}

	[Fact]
	public void TheSameDescription_GivesOneAssembly()
	{
		Assembly first = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/same/{Hub}")]);
		Assembly second = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/same/{Hub}")]);

		Assert.Same(first, second);
	}

	[Fact]
	public async Task EightCallsAtOnce_GiveOneAssembly()
	{
		using ManualResetEventSlim start = new();

		Task<Assembly>[] calls =
		[
			.. Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
			{
				start.Wait();
				return UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/parallel/{Hub}"), new UiPageRoute(typeof(OtherProbePage), "/parallel/other")]);
			})),
		];

		start.Set();
		Assembly[] assemblies = await Task.WhenAll(calls);

		Assert.All(assemblies, assembly => Assert.Same(assemblies[0], assembly));
	}

	[Fact]
	public void TheOrderOfThePagesAndTemplates_DoesNotChangeTheName()
	{
		Assembly first = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/order/a", "/order/b"), new UiPageRoute(typeof(OtherProbePage), "/order/c")]);
		Assembly second = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(OtherProbePage), "/order/c"), new UiPageRoute(typeof(ProbePage), "/order/b", "/order/a")]);

		Assert.Same(first, second);
		Assert.Matches($"^{Regex.Escape(PREFIX)}[.][0-9a-f]{{16}}$", first.GetName().Name);
	}

	[Fact]
	public void OtherContent_GivesAnotherName()
	{
		Assembly first = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/content/a")]);
		Assembly otherTemplate = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/content/b")]);
		Assembly otherPage = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(OtherProbePage), "/content/a")]);
		Assembly splitTemplates = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/content/a", "/content/b")]);

		string?[] names = [first.GetName().Name, otherTemplate.GetName().Name, otherPage.GetName().Name, splitTemplates.GetName().Name];

		Assert.Equal(4, names.Distinct().Count());
	}

	[Fact]
	public void TwoBasesInOneProcess_GetTwoAssembliesThatRouteOnlyTheirOwnAddresses()
	{
		Assembly nested = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/ops/wf/{Hub}/x")]);
		Assembly root = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/{Hub}/x")]);

		Assert.NotEqual(nested.GetName().Name, root.GetName().Name);
		Assert.NotSame(nested, root);
		Assert.Equal("hub=h;rest=", RenderRoute("ops/wf/h/x", nested).Find("span").TextContent);
		Assert.Equal("hub=h;rest=", RenderRoute("h/x", root).Find("span").TextContent);
		Assert.Equal("nothing here", RenderRoute("h/x", nested).Markup);
		Assert.Equal("nothing here", RenderRoute("ops/wf/h/x", root).Markup);
	}

	[Fact]
	public void ACatchAllThatTheOtherBaseWouldTake_IsNotTakenByTheEmptyBase()
	{
		Assembly root = UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/{Hub}/x")]);

		Assert.Equal("nothing here", RenderRoute("elsewhere/h/x", root).Markup);
	}

	[Fact]
	public void ANullPrefix_IsRefused()
		=> Assert.Throws<ArgumentNullException>(() => UiRouteAssemblies.Build(null!, [new UiPageRoute(typeof(ProbePage), "/a")]));

	[Fact]
	public void AnEmptyPrefix_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(" ", [new UiPageRoute(typeof(ProbePage), "/a")]));

	[Fact]
	public void NoPages_AreRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, []));

	[Fact]
	public void APageNamedTwice_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/a"), new UiPageRoute(typeof(ProbePage), "/b")]));

	[Fact]
	public void AnAbstractPage_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(AbstractProbePage), "/a")]));

	[Fact]
	public void ASealedPage_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(SealedProbePage), "/a")]));

	[Fact]
	public void ANonPublicPage_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(HiddenProbePage), "/a")]));

	[Fact]
	public void ATypeThatIsNotAComponent_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(NotAComponent), "/a")]));

	[Fact]
	public void APageWithoutAParameterlessConstructor_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ConstructorProbePage), "/a")]));

	[Fact]
	public void APageWithoutATemplate_IsRefused()
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage))]));

	[Theory]
	[InlineData("a")]
	[InlineData("")]
	[InlineData("hubs/{Hub}")]
	public void ATemplateThatDoesNotStartWithASlash_IsRefused(string template)
		=> Assert.Throws<ArgumentException>(() => UiRouteAssemblies.Build(PREFIX, [new UiPageRoute(typeof(ProbePage), "/ok", template)]));

	[Fact]
	public void ANullPage_IsRefused()
		=> Assert.Throws<ArgumentNullException>(() => UiRouteAssemblies.Build(PREFIX, [null!]));

	[Fact]
	public void ADescriptionWithoutAPage_IsRefused()
		=> Assert.Throws<ArgumentNullException>(() => new UiPageRoute(null!, "/a"));

	private IRenderedComponent<Router> RenderRoute(string address, Assembly routes)
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		return Render<Router>(parameters => parameters
			.Add(router => router.AppAssembly, typeof(UiRouteAssembliesTests).Assembly)
			.Add(router => router.AdditionalAssemblies, [routes])
			.Add(router => router.Found, _found)
			.Add(router => router.NotFoundPage, typeof(ProbeNotFoundPage)));
	}
}

/// <summary>A page that shows the two parameters its templates bind.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A generated class can only derive from a public page.")]
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "probe-role")]
public class ProbePage : ComponentBase
{
	/// <summary>Gets or sets the hub of the address.</summary>
	[Parameter]
	public string? Hub { get; set; }

	/// <summary>Gets or sets the rest of the address.</summary>
	[Parameter]
	public string? Rest { get; set; }

	/// <inheritdoc/>
	protected override void BuildRenderTree(RenderTreeBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.OpenElement(0, "span");
		builder.AddContent(1, string.Create(CultureInfo.InvariantCulture, $"hub={Hub};rest={Rest}"));
		builder.CloseElement();
	}
}

/// <summary>What the router shows for an address no page answers.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A router only finds exported components.")]
[Route("/probe-not-found")]
public sealed class ProbeNotFoundPage : ComponentBase
{
	/// <inheritdoc/>
	protected override void BuildRenderTree(RenderTreeBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.AddContent(0, "nothing here");
	}
}

/// <summary>A second page, so that a description can hold two.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A generated class can only derive from a public page.")]
public class OtherProbePage : ComponentBase
{
}

/// <summary>A page that cannot be derived from.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Refused for being abstract, not for being hidden.")]
public abstract class AbstractProbePage : ComponentBase
{
}

/// <summary>A page that cannot be derived from.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Refused for being sealed, not for being hidden.")]
public sealed class SealedProbePage : ComponentBase
{
}

/// <summary>A page that is not visible outside the tests.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read.")]
[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A page that is refused for not being public must otherwise qualify.")]
internal class HiddenProbePage : ComponentBase
{
}

/// <summary>A page that needs an argument to be created.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Refused for its constructor, not for being hidden.")]
public class ConstructorProbePage : ComponentBase
{
	/// <summary>Creates the page.</summary>
	/// <param name="value">An argument the router cannot supply.</param>
	[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The parameter is the point of the type.")]
	public ConstructorProbePage(int value)
	{
	}
}

/// <summary>A public class that is no component.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Refused for not being a component, not for being hidden.")]
public class NotAComponent
{
}
