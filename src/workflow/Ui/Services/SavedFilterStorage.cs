// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>One saved list filter.</summary>
/// <param name="Name">What the user called it.</param>
/// <param name="Query">The filters as the query of the list's address holds them, without the question mark.</param>
internal sealed record SavedFilter(string Name, string Query);

/// <summary>Where the filters of one user, list and task hub are kept.</summary>
/// <param name="Preference">The preference that holds them.</param>
/// <param name="Legacy">The key of the local storage of the browser under which they were kept before.</param>
internal sealed record SavedFilterKeys(UiPreferenceKey<SavedFilter[]> Preference, string Legacy);

/// <summary>The serialization of saved filters, which needs no reflection.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SavedFilter[]))]
internal sealed partial class SavedFilterJsonContext : JsonSerializerContext;

/// <summary>
/// Keeps the saved filters of a list in the user's preferences, apart for each user and each task hub.
/// </summary>
/// <remarks>
/// <para>
/// Only what a list's address already says is kept, so nothing secret: no token, no credential and no payload. The name
/// of the preference is a hash over the user, the list and the task hub, so that it spells out none of them. Where only
/// the name and the roles of a user reach the browser, the name stands for the user.
/// </para>
/// <para>
/// Filters kept before under a key of the local storage of the browser are carried over: where the preferences hold no
/// value, that key is read, what it holds is written to the preferences and the key is removed. The key stays when the
/// preferences did not take the value. Once the preferences hold a value, it is the one that counts.
/// </para>
/// <para>
/// What is stored is the user's to clear and may be edited, so what cannot be understood counts as no saved filter.
/// Everything is bounded, which also keeps what a server render mode receives from the browser small. A store that fails
/// says so. A store that implements <see cref="IUiPreferencePersistence"/>, as the one the kit brings does, is also asked
/// whether it can be reached and whether it kept what it was given.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SavedFilterStorage
{
	/// <summary>The most filters one list keeps.</summary>
	public const int MAXIMUM_FILTERS = 25;

	/// <summary>The longest name of a filter.</summary>
	public const int MAXIMUM_NAME_LENGTH = 64;

	/// <summary>The longest query of a filter.</summary>
	public const int MAXIMUM_QUERY_LENGTH = 600;

	/// <summary>The browser function that reads a text stored before.</summary>
	public const string READ_FUNCTION = "localStorage.getItem";

	/// <summary>The browser function that removes a text stored before.</summary>
	public const string REMOVE_FUNCTION = "localStorage.removeItem";

	private const string KEY_NAMESPACE = "workflow";
	private const string NAME_PREFIX = "filters-";
	private const int NAME_HASH_LENGTH = 32;
	private const string LEGACY_PREFIX = "goldbull.workflow.filters.v1";

	/// <summary>Names where the filters of a user are kept.</summary>
	/// <param name="user">The user.</param>
	/// <param name="list">The list the filters are of.</param>
	/// <param name="taskHub">The task hub the list shows.</param>
	/// <returns>
	/// The keys, or <see langword="null"/> for a user nothing identifies, whose filters are not kept: they could be shown
	/// to somebody else.
	/// </returns>
	public static SavedFilterKeys? KeysFor(ClaimsPrincipal user, string list, string taskHub)
	{
		ArgumentNullException.ThrowIfNull(user);
		ArgumentException.ThrowIfNullOrWhiteSpace(list);
		ArgumentException.ThrowIfNullOrWhiteSpace(taskHub);

		if (user.Identity is not { IsAuthenticated: true } identity)
		{
			return null;
		}

		string? subject = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? identity.Name;

		if (string.IsNullOrEmpty(subject))
		{
			return null;
		}

		string? issuer = user.FindFirst("iss")?.Value;
		string name = NAME_PREFIX + Hash(issuer, subject, list, taskHub)[..NAME_HASH_LENGTH];

		return new SavedFilterKeys(
			new UiPreferenceKey<SavedFilter[]>(KEY_NAMESPACE, name, SavedFilterJsonContext.Default.SavedFilterArray),
			$"{LEGACY_PREFIX}:{list}:{Uri.EscapeDataString(taskHub)}:{Hash(issuer, subject)}");
	}

	/// <summary>Reads the stored filters, carrying over those kept before.</summary>
	/// <param name="store">The preferences of the user.</param>
	/// <param name="runtime">The script runtime of the component, for the key used before.</param>
	/// <param name="keys">Where they are kept.</param>
	/// <param name="cancellationToken">A token to stop waiting for the store.</param>
	/// <returns>A task completing with the filters, or <see langword="null"/> when the store cannot be read.</returns>
	/// <remarks>The read is canceled through <paramref name="cancellationToken"/>, which then counts as unreadable.</remarks>
	public static async Task<List<SavedFilter>?> TryReadAsync(IUiPreferenceStore store, IJSRuntime runtime, SavedFilterKeys keys, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(runtime);
		ArgumentNullException.ThrowIfNull(keys);

		try
		{
			if (store is IUiPreferencePersistence persistence && !await persistence.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
			{
				return null;
			}

			SavedFilter[]? stored = await store.GetAsync(keys.Preference, cancellationToken).ConfigureAwait(false);

			if (stored is not null)
			{
				return Usable(stored);
			}
		}
		catch (Exception exception) when (IsStorageFailure(exception))
		{
			return null;
		}

		return await CarryOverAsync(store, runtime, keys, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Stores filters in place of those kept so far.</summary>
	/// <param name="store">The preferences of the user.</param>
	/// <param name="keys">Where they are kept.</param>
	/// <param name="filters">The filters.</param>
	/// <param name="cancellationToken">A token to stop waiting for the store.</param>
	/// <returns>A task completing with <see langword="true"/> when the store took them.</returns>
	/// <remarks>The write is canceled through <paramref name="cancellationToken"/>, which then counts as not taken.</remarks>
	public static async Task<bool> TryWriteAsync(IUiPreferenceStore store, SavedFilterKeys keys, IReadOnlyList<SavedFilter> filters, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(keys);
		ArgumentNullException.ThrowIfNull(filters);

		try
		{
			if (store is IUiPreferencePersistence persistence)
			{
				return await persistence.TrySetAsync<SavedFilter[]>(keys.Preference, [.. filters], cancellationToken).ConfigureAwait(false);
			}

			await store.SetAsync(keys.Preference, [.. filters], cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (Exception exception) when (IsStorageFailure(exception))
		{
			return false;
		}
	}

	/// <summary>Reads what is stored.</summary>
	/// <param name="text">The stored text, or <see langword="null"/> when nothing is.</param>
	/// <returns>The filters that can be used: named, once each by name, and within the bounds.</returns>
	internal static List<SavedFilter> Parse(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return [];
		}

		try
		{
			SavedFilter[]? stored = JsonSerializer.Deserialize(text, SavedFilterJsonContext.Default.SavedFilterArray);

			return stored is null ? [] : Usable(stored);
		}
		catch (JsonException)
		{
			return [];
		}
	}

	private static List<SavedFilter> Usable(SavedFilter[] stored)
		=> [.. stored.Where(IsUsable).DistinctBy(static filter => filter.Name, StringComparer.OrdinalIgnoreCase).Take(MAXIMUM_FILTERS)];

	// The patterns also answer for what the text left out or set to null.
	private static bool IsUsable(SavedFilter? filter)
		=> filter is { Name: { Length: > 0 and <= MAXIMUM_NAME_LENGTH }, Query: { Length: > 0 and <= MAXIMUM_QUERY_LENGTH } };

	private static string Hash(params string?[] parts) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));

	// The key used before is in the browser whatever the store is. A browser that cannot be asked has nothing to carry over.
	private static async Task<List<SavedFilter>> CarryOverAsync(IUiPreferenceStore store, IJSRuntime runtime, SavedFilterKeys keys, CancellationToken cancellationToken)
	{
		List<SavedFilter> before = [];

		try
		{
			before = Parse(await runtime.InvokeAsync<string?>(READ_FUNCTION, cancellationToken, keys.Legacy).ConfigureAwait(false));

			if (before.Count > 0 && await TryWriteAsync(store, keys, before, cancellationToken).ConfigureAwait(false))
			{
				await runtime.InvokeVoidAsync(REMOVE_FUNCTION, cancellationToken, keys.Legacy).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (IsStorageFailure(exception))
		{
			// What was read is still shown; a key that stayed is read again next time.
		}

		return before;
	}

	// A store or a browser that blocks or has filled its storage throws; a circuit that is gone or slow answers nothing; a
	// page that is only rendered ahead on the server has no browser to ask.
	private static bool IsStorageFailure(Exception exception)
		=> exception is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException;
}
