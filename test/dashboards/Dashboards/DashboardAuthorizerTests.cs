// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The cases of the default sharing rules.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardAuthorizerTests
{
	private static readonly DashboardAccess _owner = new(true, null);
	private static readonly DashboardAccess _viewer = new(false, DashboardPermission.View);
	private static readonly DashboardAccess _editor = new(false, DashboardPermission.Edit);
	private static readonly DashboardAccess _stranger = new(false, null);

	private static async Task<string> AllowedAsync(DashboardAccess access, DashboardPrincipal? principal = null, DashboardOptions? options = null)
	{
		DefaultDashboardAuthorizer authorizer = new(options ?? new DashboardOptions { ShareWithEveryoneRole = "publisher" });
		List<DashboardAction> allowed = [];

		foreach (DashboardAction action in Enum.GetValues<DashboardAction>())
		{
			if (await authorizer.IsAllowedAsync(principal ?? new("idp", "ann"), action, action == DashboardAction.Create ? null : access, TestContext.Current.CancellationToken).ConfigureAwait(true))
			{
				allowed.Add(action);
			}
		}

		return string.Join(',', allowed);
	}

	/// <summary>Every row of the permission table.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-010")]
	public async Task EveryRowOfTheTable_IsApplied()
	{
		Assert.Equal("Create,View,Edit,Delete,Share", await AllowedAsync(_owner));
		Assert.Equal("Create,View", await AllowedAsync(_viewer));
		Assert.Equal("Create,View,Edit", await AllowedAsync(_editor));
		Assert.Equal("Create", await AllowedAsync(_stranger));
		Assert.Equal("Create,View,Edit,Delete,Share", await AllowedAsync(_stranger, new("idp", "root", isAdministrator: true)));
	}

	/// <summary>Sharing with everyone needs the configured role, and no configured role means nobody.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-010")]
	public async Task ShareWithEveryone_NeedsTheConfiguredRole()
	{
		DashboardPrincipal publisher = new("idp", "ann", ["publisher"]);

		Assert.Contains("ShareWithEveryone", await AllowedAsync(_owner, publisher), StringComparison.Ordinal);
		Assert.DoesNotContain("ShareWithEveryone", await AllowedAsync(_viewer, publisher), StringComparison.Ordinal);
		Assert.DoesNotContain("ShareWithEveryone", await AllowedAsync(_owner, publisher, new DashboardOptions()), StringComparison.Ordinal);
		Assert.DoesNotContain("ShareWithEveryone", await AllowedAsync(_owner, new("idp", "ann", [""]), new DashboardOptions { ShareWithEveryoneRole = "" }), StringComparison.Ordinal);
	}
}
