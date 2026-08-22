// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>The serialization of the last used hub, which needs no reflection.</summary>
[JsonSerializable(typeof(string))]
internal sealed partial class LastHubJsonContext : JsonSerializerContext;

/// <summary>
/// Keeps the task hub a user last used in the user's preferences, apart for each user.
/// </summary>
/// <remarks>
/// <para>
/// The preference is visible to the server, so that the page rendered ahead already knows the hub: the store of the browser
/// also writes it to a cookie, which a server reads. The name of the preference is a hash of the name of the user, so that
/// it spells out no name. Only the name is hashed, as a browser that runs the screens holds only the name and the roles of
/// the user, so that the server and the browser come to the same key. Two people of one name on one browser only offer each
/// other a hub; whether they may use it is decided where the hub is used.
/// </para>
/// <para>
/// What is stored is the user's to clear and may be edited, so a value that is no valid hub name counts as no hub, and a
/// store that fails counts as nothing stored.
/// </para>
/// </remarks>
internal static class LastHubStorage
{
	private const string KEY_NAMESPACE = "workflow";
	private const string NAME_PREFIX = "last-hub-";
	private const int NAME_HASH_LENGTH = 32;

	/// <summary>Names the preference that holds the hub of a user.</summary>
	/// <param name="user">The user.</param>
	/// <returns>The key, or <see langword="null"/> for a user who is not signed in or has no name, who is not remembered.</returns>
	public static UiPreferenceKey<string>? KeyFor(ClaimsPrincipal user)
	{
		ArgumentNullException.ThrowIfNull(user);

		if (user.Identity is not { IsAuthenticated: true, Name: { Length: > 0 } name })
		{
			return null;
		}

		string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..NAME_HASH_LENGTH];

		return new UiPreferenceKey<string>(KEY_NAMESPACE, NAME_PREFIX + hash, LastHubJsonContext.Default.String, serverVisible: true);
	}

	/// <summary>Reads the hub a user last used.</summary>
	/// <param name="store">The preferences of the user.</param>
	/// <param name="user">The user.</param>
	/// <param name="cancellationToken">A token to stop waiting for the store.</param>
	/// <returns>A task completing with the hub, or <see langword="null"/> when none is stored, the stored one is no valid hub name or the store cannot be read.</returns>
	/// <remarks>The read is canceled through <paramref name="cancellationToken"/>, which then counts as unreadable.</remarks>
	public static async Task<string?> TryReadAsync(IUiPreferenceStore store, ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(user);

		if (KeyFor(user) is not { } key)
		{
			return null;
		}

		try
		{
			string? stored = await store.GetAsync(key, cancellationToken).ConfigureAwait(false);

			return WorkflowHubName.IsValid(stored) ? stored : null;
		}
		catch (Exception exception) when (IsStorageFailure(exception))
		{
			return null;
		}
	}

	/// <summary>Stores the hub a user used last.</summary>
	/// <param name="store">The preferences of the user.</param>
	/// <param name="user">The user.</param>
	/// <param name="hub">The name of the hub.</param>
	/// <param name="cancellationToken">A token to stop waiting for the store.</param>
	/// <returns>A task completing with <see langword="true"/> when the store took it; <see langword="false"/> for a user who is not remembered, a name that is no valid hub name, or a store that failed.</returns>
	/// <remarks>The write is canceled through <paramref name="cancellationToken"/>, which then counts as not taken.</remarks>
	public static async Task<bool> TryWriteAsync(IUiPreferenceStore store, ClaimsPrincipal user, string hub, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(user);
		ArgumentNullException.ThrowIfNull(hub);

		if (!WorkflowHubName.IsValid(hub) || KeyFor(user) is not { } key)
		{
			return false;
		}

		try
		{
			await store.SetAsync(key, hub, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (Exception exception) when (IsStorageFailure(exception))
		{
			return false;
		}
	}

	// A store or a browser that blocks or has filled its storage throws; a circuit that is gone or slow answers nothing; a
	// page that is only rendered ahead on the server has no browser to ask.
	private static bool IsStorageFailure(Exception exception)
		=> exception is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException;
}
