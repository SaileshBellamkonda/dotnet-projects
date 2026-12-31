// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.AspNetCore.Components;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>The base of the screens that change something: what the user may do, and one change at a time.</summary>
public abstract class OpsEditScreen : OpsScreen
{
	[Inject]
	private OpsRotaPlusPermissionProvider Permissions { get; set; } = default!;

	/// <summary>Gets whether a change is being sent.</summary>
	private protected bool Busy { get; private set; }

	/// <summary>Gets or sets what the screen says about the last change.</summary>
	private protected string? Notice { get; set; }

	private protected ValueTask<bool> MayAsync(string policy) => Permissions.IsGrantedAsync(policy, Lifetime);

	/// <summary>Sends one change and says how it went.</summary>
	/// <param name="change">The call that changes something.</param>
	/// <param name="done">What to say when it worked.</param>
	/// <returns>Whether it worked; <see langword="false"/> too when another change was still running.</returns>
	private protected async Task<bool> ChangeAsync(Func<Task<IApiResponse>> change, string done)
	{
		// A second click can arrive before the disabled button is drawn.
		if (Busy)
		{
			return false;
		}

		Busy = true;
		Notice = null;
		IApiResponse? response = await ApiCall.TrySendAsync(change, Lifetime).ConfigureAwait(true);
		Busy = false;

		if (response is { IsSuccessStatusCode: true })
		{
			Notice = done;
			return true;
		}

		HttpStatusCode? status = response?.StatusCode;
		Notice = ApiProblem.Reason(response) ?? ApiCall.Describe(status);
		return false;
	}
}
