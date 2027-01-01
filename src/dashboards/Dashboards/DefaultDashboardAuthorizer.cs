// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The default sharing rules. The owner and an administrator may do everything; a share gives view or edit.</summary>
public sealed class DefaultDashboardAuthorizer : IDashboardAuthorizer
{
	private readonly DashboardOptions _options;

	/// <summary>Initializes a new instance of the <see cref="DefaultDashboardAuthorizer"/> class.</summary>
	/// <param name="options">Names the role that may share with everyone.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public DefaultDashboardAuthorizer(DashboardOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
	}

	/// <inheritdoc/>
	public ValueTask<bool> IsAllowedAsync(DashboardPrincipal principal, DashboardAction action, DashboardAccess? access, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(principal);

		bool manages = access is not null && (access.IsOwner || principal.IsAdministrator);

		return ValueTask.FromResult(action switch
		{
			DashboardAction.Create => true,
			DashboardAction.View => manages || access?.SharedPermission is not null,
			DashboardAction.Edit => manages || access?.SharedPermission == DashboardPermission.Edit,
			DashboardAction.Delete or DashboardAction.Share => manages,
			DashboardAction.ShareWithEveryone => manages && !string.IsNullOrWhiteSpace(_options.ShareWithEveryoneRole)
				&& principal.Roles.Contains(_options.ShareWithEveryoneRole, StringComparer.Ordinal),
			_ => false,
		});
	}
}
