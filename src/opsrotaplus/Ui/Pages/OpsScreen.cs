// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.AspNetCore.Components;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>The base of the OpsRotaPlus screens: the API client and a token that ends with the screen.</summary>
public abstract class OpsScreen : ComponentBase, IDisposable
{
	/// <summary>The format of times on the screens, shown in the viewer's time zone.</summary>
	private protected const string TIME_FORMAT = "yyyy-MM-dd HH:mm";

	private readonly CancellationTokenSource _lifetime = new();

	private bool _disposed;

	[Inject]
	private protected IOpsRotaPlusApiClient Client { get; set; } = default!;

	private protected CancellationToken Lifetime => _disposed ? new CancellationToken(canceled: true) : _lifetime.Token;

	/// <summary>Ends what the screen still runs.</summary>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>Releases what the screen holds.</summary>
	/// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			_lifetime.Cancel();
			_lifetime.Dispose();
		}
	}

	/// <summary>Gets the names of the users; a user who cannot be read has no entry.</summary>
	private protected async Task<Dictionary<Guid, string>> ReadUserNamesAsync()
	{
		(IReadOnlyList<UserResponse>? users, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListUsersAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		return users?.ToDictionary(static user => user.Id, static user => user.FullName ?? user.UserId) ?? [];
	}

	private protected static string NameOf(Dictionary<Guid, string> users, Guid id) => users.GetValueOrDefault(id, "Unknown user");
}
