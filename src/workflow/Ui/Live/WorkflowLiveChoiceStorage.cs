// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Live;

/// <summary>The serialization of the live-update choice, which needs no reflection.</summary>
[JsonSerializable(typeof(string))]
internal sealed partial class WorkflowLiveJsonContext : JsonSerializerContext;

/// <summary>
/// Keeps the user's choice of how the screens are kept up to date in the user's preferences.
/// </summary>
/// <remarks>
/// <para>
/// The preference holds the <see cref="WorkflowLiveChoice.Key"/> of the choice, one short word that names nothing secret.
/// A choice kept before under a key of the local storage of the browser is carried over: where the preferences hold no
/// value, that key is read, the choice is written to the preferences and the key is removed. The key stays when the
/// preferences did not take the value. Once the preferences hold a value, it is the one that counts.
/// </para>
/// <para>
/// What is stored is the user's to clear and may be blocked or edited, so nothing here assumes that what was written can
/// be read back: a read that fails, and text that is none of the choices, count as no choice.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class WorkflowLiveChoiceStorage
{
	/// <summary>The browser function that reads a text stored before.</summary>
	public const string READ_FUNCTION = "localStorage.getItem";

	/// <summary>The browser function that removes a text stored before.</summary>
	public const string REMOVE_FUNCTION = "localStorage.removeItem";

	/// <summary>The key of the local storage of the browser the choice was kept under before, as the plain word.</summary>
	public const string LEGACY_KEY = "goldbull.workflow.live.v1";

	/// <summary>Gets the preference that holds the choice.</summary>
	public static UiPreferenceKey<string> Preference { get; } = new("workflow", "live-choice", WorkflowLiveJsonContext.Default.String);

	/// <summary>Reads the stored choice, carrying over one kept before.</summary>
	/// <param name="store">The preferences of the user.</param>
	/// <param name="runtime">The script runtime of the tab, for the key used before.</param>
	/// <param name="cancellationToken">A token to stop waiting for the store.</param>
	/// <returns>A task completing with the choice, or <see langword="null"/> when none is stored or the store cannot be read.</returns>
	/// <remarks>The read is canceled through <paramref name="cancellationToken"/>, which then counts as unreadable.</remarks>
	public static async Task<WorkflowLiveChoice?> TryReadAsync(IUiPreferenceStore store, IJSRuntime runtime, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(runtime);

		WorkflowLiveChoice? choice = null;

		try
		{
			string? stored = await store.GetAsync(Preference, cancellationToken).ConfigureAwait(false);

			if (stored is not null)
			{
				return WorkflowLiveChoice.TryParse(stored, out choice) ? choice : null;
			}

			string? before = await runtime.InvokeAsync<string?>(READ_FUNCTION, cancellationToken, LEGACY_KEY).ConfigureAwait(false);

			if (WorkflowLiveChoice.TryParse(before, out choice) && await TryWriteAsync(store, choice, cancellationToken).ConfigureAwait(false))
			{
				await runtime.InvokeVoidAsync(REMOVE_FUNCTION, cancellationToken, LEGACY_KEY).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (IsStorageFailure(exception))
		{
			// A choice that was read still counts.
		}

		return choice;
	}

	/// <summary>Stores a choice in place of the one kept so far.</summary>
	/// <param name="store">The preferences of the user.</param>
	/// <param name="choice">The choice.</param>
	/// <param name="cancellationToken">A token to stop waiting for the store.</param>
	/// <returns>A task completing with <see langword="true"/> when the store took it.</returns>
	/// <remarks>The write is canceled through <paramref name="cancellationToken"/>, which then counts as not taken.</remarks>
	public static async Task<bool> TryWriteAsync(IUiPreferenceStore store, WorkflowLiveChoice choice, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(choice);

		try
		{
			if (store is IUiPreferencePersistence persistence)
			{
				return await persistence.TrySetAsync(Preference, choice.Key, cancellationToken).ConfigureAwait(false);
			}

			await store.SetAsync(Preference, choice.Key, cancellationToken).ConfigureAwait(false);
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
