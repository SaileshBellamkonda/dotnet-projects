// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.JSInterop;

namespace GoldBull.Ui.Components;

/// <summary>
/// What several components of the kit share: where its script is, which clock they read and how they reach the
/// clipboard and the query string.
/// </summary>
internal static class KitSupport
{
	/// <summary>
	/// The path of the script module of the kit.
	/// </summary>
	public const string SCRIPT_PATH = "./_content/GoldBull.Ui/ui.js";

	/// <summary>
	/// Where the copy of CodeMirror that comes with the kit is served, relative to the base address of the application.
	/// </summary>
	public const string CODE_MIRROR_PATH = "_content/GoldBull.Ui/vendor/codemirror";

	private const string CLIPBOARD_WRITE = "navigator.clipboard.writeText";

	/// <summary>
	/// Gets the clock of the host: its registered <see cref="TimeProvider"/>, or the system clock.
	/// </summary>
	/// <param name="services">The services of the component.</param>
	/// <returns>The clock to read time and create timers with.</returns>
	public static TimeProvider Clock(IServiceProvider services)
		=> services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;

	/// <summary>
	/// Writes a text to the clipboard of the browser.
	/// </summary>
	/// <param name="runtime">The script runtime of the component.</param>
	/// <param name="text">The text to write.</param>
	/// <param name="cancellationToken">A token to stop waiting for the browser.</param>
	/// <returns>A task completing with <see langword="true"/> when the browser took the text.</returns>
	/// <remarks>
	/// A browser refuses outside a secure context and may refuse without a recent user gesture, so a refusal is an
	/// ordinary answer here and not an error.
	/// </remarks>
	public static async Task<bool> TryCopyAsync(IJSRuntime runtime, string text, CancellationToken cancellationToken)
	{
		try
		{
			await runtime.InvokeVoidAsync(CLIPBOARD_WRITE, cancellationToken, text).ConfigureAwait(true);
			return true;
		}
		catch (JSException)
		{
			return false;
		}
		catch (JSDisconnectedException)
		{
			return false;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}

	/// <summary>
	/// Reads one parameter of the query string of an address.
	/// </summary>
	/// <param name="address">An absolute address.</param>
	/// <param name="name">The name of the parameter, compared ignoring case.</param>
	/// <returns>The decoded value of its first occurrence, or <see langword="null"/> when the address has none.</returns>
	public static string? QueryValue(string address, string name)
	{
		foreach (string pair in new Uri(address).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
		{
			int separator = pair.IndexOf('=', StringComparison.Ordinal);
			string key = Decode(separator < 0 ? pair : pair[..separator]);

			if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
			{
				return separator < 0 ? string.Empty : Decode(pair[(separator + 1)..]);
			}
		}

		return null;
	}

	private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
