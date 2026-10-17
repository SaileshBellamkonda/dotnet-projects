// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the navigation: how entries are grouped and ordered, which of them a user sees, and what it says while it asks,
/// after a failure and to a user who may open nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellNavMenuTests : ShellTestContext
{
	[Fact]
	public void EntriesOutsideAGroupComeFirst_ThenTheGroupsInTheirOrder()
	{
		Services.AddUiModule(new UiModule("one", typeof(ShellNavMenuTests).Assembly)
		{
			NavGroups = [new("operations", "Operations", 20), new("administration", "Administration", 10)],
			NavItems =
			[
				new("Workers", "workers") { GroupId = "operations", Order = 2 },
				new("Runs", "runs") { GroupId = "operations", Order = 1 },
				new("Home", string.Empty),
				new("Keys", "keys") { GroupId = "administration" },
			],
		});
		Services.AddUiModule(new UiModule("two", typeof(ShellNavMenuTests).Assembly)
		{
			NavGroups = [new("operations", "A later name")],
			NavItems =
			[
				new("Alerts", "/alerts") { GroupId = "operations", Order = 1 },
				new("Stray", "stray") { GroupId = "undeclared", Order = 1 },
			],
		});

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Equal(["Home", "Stray", "Keys", "Alerts", "Runs", "Workers"], Titles(menu));
		Assert.Equal([".", "stray", "keys", "alerts", "runs", "workers"], menu.FindAll("nav a").Select(link => link.GetAttribute("href")));
		Assert.Equal(["Administration", "Operations"], menu.FindAll(".ui-shell-nav-heading").Select(heading => heading.TextContent.Trim()));
		Assert.Equal("NAV", menu.Find("[aria-label=Main]").TagName);
	}

	[Fact]
	public void AnEntryThatNeedsAPermission_IsShownOnlyWhenTheProviderOfItsModuleGrantsIt()
	{
		Services.AddSingleton<IUiPermissionProvider>(new FakePermissions("guarded", "reports.read"));
		Services.AddUiModule(new UiModule("guarded", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems =
			[
				new("Granted", "granted") { RequiredPermission = "reports.read" },
				new("Refused", "refused") { RequiredPermission = "reports.write" },
				new("Open", "open"),
			],
		});
		Services.AddUiModule(new UiModule("unprovided", typeof(ShellNavMenuTests).Assembly)
		{
			NavGroups = [new("empty", "Empty group")],
			NavItems = [new("Unanswered", "unanswered") { GroupId = "empty", RequiredPermission = "reports.read" }],
		});

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		menu.WaitForAssertion(() => Assert.Equal(["Granted", "Open"], Titles(menu)));
		Assert.Empty(menu.FindAll(".ui-shell-nav-heading"));
	}

	[Fact]
	public void AFailedLookup_HidesTheEntryAndAsksAgainOnTheNextPage()
	{
		FakePermissions permissions = new("guarded", "reports.read") { Fails = true };
		AddGuardedModule(permissions);
		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();
		Assert.Empty(menu.FindAll("nav a"));

		permissions.Fails = false;
		Services.GetRequiredService<NavigationManager>().NavigateTo("elsewhere");

		menu.WaitForAssertion(() => Assert.Equal(["Reports"], Titles(menu)));
	}

	[Fact]
	public void AChangeOfThePermissions_IsAskedAbout()
	{
		FakePermissions permissions = new("guarded");
		AddGuardedModule(permissions);
		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();
		Assert.Empty(menu.FindAll("nav a"));

		permissions.Grant("reports.read");

		menu.WaitForAssertion(() => Assert.Equal(["Reports"], Titles(menu)));
	}

	[Fact]
	public void AnEntryThatMatchesExactly_IsNotCurrentBelowItsAddress()
	{
		Services.AddUiModule(new UiModule("one", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems =
			[
				new("Overview", "reports") { MatchExact = true },
				new("Archive", "reports/archive") { Order = 1 },
			],
		});
		Services.GetRequiredService<NavigationManager>().NavigateTo("reports/archive");

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Equal(["Archive"], menu.FindAll("a[aria-current=page]").Select(link => link.TextContent.Trim()));
	}

	[Fact]
	public void WhileThePermissionsAreAsked_APlaceholderStandsForTheGuardedEntries()
	{
		TaskCompletionSource<bool> answer = new();
		Services.AddSingleton<IUiPermissionProvider>(new PendingPermissions("guarded", answer.Task));
		Services.AddUiModule(new UiModule("guarded", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Open", "open"), new("Reports", "reports") { RequiredPermission = "reports.read" }],
		});

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		IElement loading = menu.Find("[data-testid=nav-loading]");
		Assert.Equal("status", loading.GetAttribute("role"));
		Assert.NotEmpty(loading.QuerySelectorAll("[data-slot=sidebar-menu-skeleton]"));
		Assert.Equal(["Open"], Titles(menu));

		answer.SetResult(true);

		menu.WaitForAssertion(() => Assert.Empty(menu.FindAll("[data-testid=nav-loading]")));
		Assert.Equal(["Open", "Reports"], Titles(menu));
	}

	[Fact]
	public void AFailedLookup_IsSaid_AndRetryAsksAgain()
	{
		FakePermissions permissions = new("guarded", "reports.read") { Fails = true };
		AddGuardedModule(permissions);
		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();
		Assert.Contains("Could not load your menu", menu.Find("[data-testid=nav-failed]").TextContent, StringComparison.Ordinal);
		Assert.Empty(menu.FindAll("[data-testid=nav-no-access]"));

		permissions.Fails = false;
		menu.Find("[data-testid=nav-retry]").Click();

		menu.WaitForAssertion(() => Assert.Equal(["Reports"], Titles(menu)));
		Assert.Empty(menu.FindAll("[data-testid=nav-failed]"));
	}

	[Fact]
	public void AUserWhoMayOpenNothing_IsToldSo_WithTheirName()
	{
		Authorization.SetAuthorized("alice");
		AddGuardedModule(new FakePermissions("guarded"));

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		string said = menu.Find("[data-testid=nav-no-access]").TextContent;
		Assert.Contains("You have no access to any page yet.", said, StringComparison.Ordinal);
		Assert.Contains("Signed in as alice.", said, StringComparison.Ordinal);
	}

	[Fact]
	public void AUserWhoMayOpenAPage_OrAMenuWithNothingGuarded_IsNotTold()
	{
		AddGuardedModule(new FakePermissions("guarded"));
		Services.AddUiModule(new UiModule("open", typeof(ShellNavMenuTests).Assembly) { NavItems = [new("Open", "open")] });

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Empty(menu.FindAll("[data-testid=nav-no-access]"));
		Assert.Equal(["Open"], Titles(menu));
	}

	[Fact]
	public void WithoutEntries_NothingIsSaid()
	{
		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Empty(menu.FindAll("[data-testid]"));
		Assert.Empty(menu.FindAll("a"));
	}

	[Theory]
	[InlineData("reports", "reports")]
	[InlineData("reports?page=2", "reports")]
	[InlineData("reports/7", "reports")]
	[InlineData("reports-archive", null)]
	public void TheEntryOfThePage_IsMarkedCurrent(string address, string? current)
	{
		Services.AddUiModule(new UiModule("one", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Home", string.Empty), new("Reports", "reports") { Order = 1 }],
		});
		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		menu.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(address));

		menu.WaitForAssertion(() => Assert.Equal(
			current is null ? [] : [current],
			menu.FindAll("a[aria-current=page]").Select(static link => link.GetAttribute("href"))));
	}

	[Fact]
	public void AnIcon_IsAKeyOrTheModulesOwnSvg_AndOtherTextDrawsNone()
	{
		Services.AddUiModule(new UiModule("one", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems =
			[
				new("Own", "own") { Icon = "<svg viewBox=\"0 0 24 24\" data-testid=\"own-icon\"><circle r=\"4\"/></svg>" },
				new("Kit", "kit") { Icon = UiIcons.DASHBOARD, Order = 1 },
				new("Other", "other") { Icon = "<b>bold</b>", Order = 2 },
			],
		});

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Single(menu.FindAll("a[href=own] svg[data-testid=own-icon] circle"));
		Assert.Single(menu.FindAll("a[href=kit] svg"));
		Assert.Empty(menu.FindAll("a[href=other] svg, a[href=other] b"));
		Assert.Equal(["Own", "Kit", "Other"], Titles(menu));
	}

	[Fact]
	public void TheResolverOfAModule_GivesTheAddressOfItsEntries_AndOtherModulesKeepTheirs()
	{
		Services.AddScoped<IUiNavLinkResolver>(static _ => new FakeResolver("hubbed", "hubs/a", "hubs/b"));
		Services.AddUiModule(new UiModule("hubbed", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Instances", "hubs/a/instances"), new("Dashboard", "hubs/a") { MatchExact = true }, new("Keys", "admin/keys")],
		});
		Services.AddUiModule(new UiModule("plain", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Own", "hubs/a/own")],
		});

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Equal(
			["hubs/b", "hubs/b/instances", "admin/keys", "hubs/a/own"],
			menu.FindAll("nav a").Select(static link => link.GetAttribute("href")));
	}

	[Fact]
	public void TheEntryOfThePage_IsMarkedByItsResolvedAddress()
	{
		Services.AddScoped<IUiNavLinkResolver>(static _ => new FakeResolver("hubbed", "hubs/a", "hubs/b"));
		Services.AddUiModule(new UiModule("hubbed", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Instances", "hubs/a/instances"), new("Runs", "hubs/a/runs")],
		});
		Services.GetRequiredService<NavigationManager>().NavigateTo("hubs/b/instances/i-1");

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Equal(["Instances"], menu.FindAll("nav a[data-active=true]").Select(static link => link.TextContent.Trim()));
	}

	[Fact]
	public void AModuleWithoutAResolver_KeepsItsAddressesAndItsActiveEntryExactly()
	{
		Services.AddScoped<IUiNavLinkResolver>(static _ => new FakeResolver("other", "hubs/a", "hubs/b"));
		Services.AddUiModule(new UiModule("plain", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Instances", "hubs/a/instances"), new("Home", string.Empty) { MatchExact = true }, new("Slash", "/slash")],
		});
		Services.GetRequiredService<NavigationManager>().NavigateTo("hubs/a/instances/i-1");

		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();

		Assert.Equal([".", "hubs/a/instances", "slash"], menu.FindAll("nav a").Select(static link => link.GetAttribute("href")).Order(StringComparer.Ordinal));
		Assert.Equal(["Instances"], menu.FindAll("nav a[data-active=true]").Select(static link => link.TextContent.Trim()));
	}

	[Fact]
	public async Task WhenTheResolverChanges_TheMenuRendersTheAddressesAgain_AndStopsListeningWhenDisposed()
	{
		FakeResolver resolver = new("hubbed", "hubs/a", "hubs/b");
		Services.AddScoped<IUiNavLinkResolver>(_ => resolver);
		Services.AddUiModule(new UiModule("hubbed", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Runs", "hubs/a/runs")],
		});
		IRenderedComponent<ShellNavMenu> menu = Render<ShellNavMenu>();
		Assert.Equal(1, resolver.Listeners);
		Assert.Equal("hubs/b/runs", menu.Find("nav a").GetAttribute("href"));

		resolver.To = "hubs/c";
		resolver.Raise();

		menu.WaitForAssertion(() => Assert.Equal("hubs/c/runs", menu.Find("nav a").GetAttribute("href")));

		await DisposeComponentsAsync().ConfigureAwait(true);
		Assert.Equal(0, resolver.Listeners);
	}

	private sealed class FakeResolver(string moduleId, string from, string to) : IUiNavLinkResolver
	{
		private EventHandler? _changed;

		public string ModuleId => moduleId;

		public string To { get; set; } = to;

		public int Listeners => _changed?.GetInvocationList().Length ?? 0;

		public event EventHandler? Changed
		{
			add => _changed += value;
			remove => _changed -= value;
		}

		public string Resolve(string href) => href.StartsWith(from, StringComparison.Ordinal) ? To + href[from.Length..] : href;

		public void Raise() => _changed?.Invoke(this, EventArgs.Empty);
	}

	private static IEnumerable<string> Titles(IRenderedComponent<ShellNavMenu> menu)
		=> [.. menu.FindAll("nav a").Select(link => link.TextContent.Trim())];

	private void AddGuardedModule(FakePermissions permissions)
	{
		Services.AddSingleton<IUiPermissionProvider>(permissions);
		Services.AddUiModule(new UiModule("guarded", typeof(ShellNavMenuTests).Assembly)
		{
			NavItems = [new("Reports", "reports") { RequiredPermission = "reports.read" }],
		});
	}

	private sealed class PendingPermissions(string moduleId, Task<bool> answer) : IUiPermissionProvider
	{
		public event EventHandler? Changed
		{
			add { }
			remove { }
		}

		public string ModuleId => moduleId;

		public ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default) => new(answer);
	}

	private sealed class FakePermissions(string moduleId, params string[] granted) : IUiPermissionProvider
	{
		private readonly HashSet<string> _granted = new(granted, StringComparer.Ordinal);

		public event EventHandler? Changed;

		public string ModuleId => moduleId;

		public bool Fails { get; set; }

		public ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default)
			=> Fails
				? ValueTask.FromException<bool>(new InvalidOperationException("The lookup failed."))
				: ValueTask.FromResult(_granted.Contains(permission));

		public void Grant(string permission)
		{
			_granted.Add(permission);
			Changed?.Invoke(this, EventArgs.Empty);
		}
	}
}
