// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;

using GoldBull.Ui.Components;

using Microsoft.JSInterop;

namespace GoldBull.Ui.Browser;

/// <summary>
/// Keeps preferences in the local storage of the browser.
/// </summary>
/// <param name="runtime">The script runtime of the scope.</param>
/// <param name="requestPreferences">What the browser sent with the request, when the host reads it.</param>
/// <remarks>
/// <para>
/// A value is kept as JSON under <c>ui.pref.{namespace}.{name}</c>. The store remembers what it read and wrote for its
/// scope, which is one circuit of Blazor Server or the whole application in WebAssembly. A change made in another tab
/// raises <see cref="Changed"/> and is read afresh.
/// </para>
/// <para>
/// A server-visible value is also kept in the cookie of its key, so that the next request carries it. Local storage wins:
/// a cookie that is missing or differs from it is rewritten, and the cookie alone answers only when local storage holds
/// nothing that can be read.
/// </para>
/// <para>
/// No script is loaded before the first read or write. While a page is only rendered ahead there is no browser to ask: a
/// read is answered from what the scope holds, then, for a server-visible key, from the request. A write is held by the
/// scope and not persisted. That scope is discarded with the page it rendered (on a server the request has one and the
/// circuit another; with WebAssembly it is another process), so a component writes after its first interactive render.
/// A browser that blocks local storage, or has filled it up, leaves the store working for the scope alone, which
/// <see cref="IUiPreferencePersistence"/> tells a caller that asks.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class UiBrowserPreferenceStore(IJSRuntime runtime, IUiRequestPreferences? requestPreferences = null)
	: IUiPreferenceStore, IUiPreferencePersistence, IAsyncDisposable, IDisposable
{
	private const string KEY_PREFIX = "ui.pref.";

	// The JSON by storage key. A null stands for a preference that is known to be gone.
	private readonly ConcurrentDictionary<string, string?> _values = new(StringComparer.Ordinal);
	private Task<IJSObjectReference?>? _loading;
	private IJSObjectReference? _module;
	private IJSObjectReference? _watcher;
	private DotNetObjectReference<UiBrowserPreferenceStore>? _self;
	private bool _disposed;

	/// <inheritdoc/>
	public event EventHandler<UiPreferenceChangedEventArgs>? Changed;

	/// <inheritdoc/>
	public async ValueTask<T?> GetAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		cancellationToken.ThrowIfCancellationRequested();

		string storageKey = StorageKey(key);

		if (_values.TryGetValue(storageKey, out string? known))
		{
			return TryRead(known, key.TypeInfo, out T? held) ? held : default;
		}

		IJSObjectReference? module = await GetModuleAsync(cancellationToken).ConfigureAwait(true);

		if (module is null)
		{
			return FromRequest(key);
		}

		string? stored;
		string? cookie = null;

		try
		{
			stored = await module.InvokeAsync<string?>("readStorage", cancellationToken, storageKey).ConfigureAwait(true);

			if (key.ServerVisible)
			{
				cookie = await module.InvokeAsync<string?>("readCookie", cancellationToken, key.CookieName).ConfigureAwait(true);
			}
		}
		catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
		{
			return FromRequest(key);
		}

		// What was written while the browser answered is newer than its answer.
		if (_values.TryGetValue(storageKey, out known))
		{
			return TryRead(known, key.TypeInfo, out T? written) ? written : default;
		}

		if (TryRead(stored, key.TypeInfo, out T? value))
		{
			_values.TryAdd(storageKey, stored);

			// A missing cookie differs too: one expires, and some browsers keep one that a script wrote for days only.
			if (key.ServerVisible && !string.Equals(cookie, stored, StringComparison.Ordinal) && FitsCookie(stored!))
			{
				await InvokeBrowserAsync(module, "writeCookie", cancellationToken, key.CookieName, stored).ConfigureAwait(true);
			}

			return value;
		}

		if (TryRead(cookie, key.TypeInfo, out value))
		{
			_values.TryAdd(storageKey, cookie);
			return value;
		}

		return default;
	}

	/// <inheritdoc/>
	public async ValueTask SetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default)
		=> _ = await TrySetAsync(key, value, cancellationToken).ConfigureAwait(true);

	/// <inheritdoc/>
	public async ValueTask<bool> TrySetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		cancellationToken.ThrowIfCancellationRequested();

		string json = JsonSerializer.Serialize(value, key.TypeInfo);

		if (key.ServerVisible && !FitsCookie(json))
		{
			throw new ArgumentException(
				$"The value of the server-visible preference '{key.CookieName}' is longer than the {IUiPreferenceStore.MAX_SERVER_VISIBLE_VALUE_LENGTH} characters a cookie of it may hold.",
				nameof(value));
		}

		string storageKey = StorageKey(key);

		_values[storageKey] = json;
		Changed?.Invoke(this, new UiPreferenceChangedEventArgs(key.Namespace, key.Name, removed: false, external: false));

		return await PersistAsync(storageKey, key.ServerVisible ? key.CookieName : null, json, cancellationToken).ConfigureAwait(true);
	}

	/// <inheritdoc/>
	public async ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		IJSObjectReference? module = await GetModuleAsync(cancellationToken).ConfigureAwait(true);

		// Only the browser can say that its storage is blocked. While it cannot be asked, nothing is known against it.
		if (module is null)
		{
			return true;
		}

		try
		{
			return await module.InvokeAsync<bool>("isStorageAvailable", cancellationToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
		{
			return true;
		}
	}

	/// <inheritdoc/>
	public async ValueTask RemoveAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		cancellationToken.ThrowIfCancellationRequested();

		string storageKey = StorageKey(key);

		_values[storageKey] = null;
		Changed?.Invoke(this, new UiPreferenceChangedEventArgs(key.Namespace, key.Name, removed: true, external: false));

		await PersistAsync(storageKey, key.ServerVisible ? key.CookieName : null, null, cancellationToken).ConfigureAwait(true);
	}

	/// <summary>
	/// Takes note of a change that another tab made. The browser calls it.
	/// </summary>
	/// <param name="storageKey">The key that changed, or <see langword="null"/> when the other tab cleared the storage.</param>
	/// <param name="removed">Whether the value is gone.</param>
	[JSInvokable]
	public void ReportStorageChange(string? storageKey, bool removed)
	{
		if (_disposed)
		{
			return;
		}

		if (storageKey is null)
		{
			// Only what this scope holds is known to have changed.
			foreach (string held in _values.Keys)
			{
				_values.TryRemove(held, out _);
				RaiseExternal(held, removed: true);
			}

			return;
		}

		if (removed)
		{
			_values[storageKey] = null;
		}
		else
		{
			_values.TryRemove(storageKey, out _);
		}

		RaiseExternal(storageKey, removed);
	}

	/// <summary>Stops following other tabs and releases the script.</summary>
	/// <returns>A task that completes once the browser has been told to stop reporting.</returns>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		await ReleaseAsync().ConfigureAwait(true);
	}

	/// <summary>Releases what the process holds, for a scope that is disposed synchronously.</summary>
	public void Dispose()
	{
		// The browser cannot be reached without waiting; its reports then find no object and are dropped.
		_disposed = true;
		_self?.Dispose();
	}

	private static string StorageKey<T>(UiPreferenceKey<T> key) => $"{KEY_PREFIX}{key.Namespace}.{key.Name}";

	// The raw length is checked first: encoding never shortens, and a huge value need not be encoded to be refused.
	private static bool FitsCookie(string json)
		=> json.Length <= IUiPreferenceStore.MAX_SERVER_VISIBLE_VALUE_LENGTH
			&& Uri.EscapeDataString(json).Length <= IUiPreferenceStore.MAX_SERVER_VISIBLE_VALUE_LENGTH;

	private static async ValueTask InvokeBrowserAsync(IJSObjectReference module, string identifier, CancellationToken cancellationToken, params object?[] arguments)
	{
		try
		{
			await module.InvokeVoidAsync(identifier, cancellationToken, arguments).ConfigureAwait(true);
		}
		catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
		{
			// The scope still holds the value.
		}
	}

	private static bool TryRead<T>(string? json, JsonTypeInfo<T> typeInfo, out T? value)
	{
		value = default;

		if (json is null)
		{
			return false;
		}

		try
		{
			value = JsonSerializer.Deserialize(json, typeInfo);
			return true;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException or FormatException or InvalidOperationException or OverflowException)
		{
			// Not only the reader refuses a value: a converter or a constructor of the type may too.
			return false;
		}
	}

	// The runtime refuses while a page is only rendered ahead, the circuit may be gone, the script may fail, and a call
	// may time out. A caller that cancels is not one of these.
	private static bool IsUnavailable(Exception exception, CancellationToken cancellationToken)
		=> exception is InvalidOperationException or JSException or JSDisconnectedException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

	private T? FromRequest<T>(UiPreferenceKey<T> key)
		=> key.ServerVisible && requestPreferences is not null ? requestPreferences.GetPreference(key) : default;

	private void RaiseExternal(string storageKey, bool removed)
	{
		if (storageKey.StartsWith(KEY_PREFIX, StringComparison.Ordinal)
			&& storageKey[KEY_PREFIX.Length..].Split('.') is [string keyNamespace, string name])
		{
			Changed?.Invoke(this, new UiPreferenceChangedEventArgs(keyNamespace, name, removed, external: true));
		}
	}

	// Answers whether local storage took the value; a removal is not reported.
	private async ValueTask<bool> PersistAsync(string storageKey, string? cookieName, string? json, CancellationToken cancellationToken)
	{
		IJSObjectReference? module = await GetModuleAsync(cancellationToken).ConfigureAwait(true);

		if (module is null)
		{
			return false;
		}

		// Writes that waited for the script together must leave the newest value behind, whichever goes on first.
		string? latest = _values.TryGetValue(storageKey, out string? held) ? held : json;

		if (latest is null)
		{
			// Storage goes first: a tab that reads in between finds the cookie alone and only reads it. The other way round
			// it would find a stored value without a cookie, and write the cookie back.
			await InvokeBrowserAsync(module, "removeStorage", cancellationToken, storageKey).ConfigureAwait(true);

			if (cookieName is not null)
			{
				await InvokeBrowserAsync(module, "removeCookie", cancellationToken, cookieName).ConfigureAwait(true);
			}

			// The value was removed meanwhile, so there was nothing left for the browser to refuse.
			return true;
		}

		bool kept = false;

		try
		{
			kept = await module.InvokeAsync<bool>("writeStorage", cancellationToken, storageKey, latest).ConfigureAwait(true);
		}
		catch (Exception exception) when (IsUnavailable(exception, cancellationToken))
		{
			// The scope still holds the value.
		}

		if (cookieName is not null && FitsCookie(latest))
		{
			await InvokeBrowserAsync(module, "writeCookie", cancellationToken, cookieName, latest).ConfigureAwait(true);
		}

		return kept;
	}

	// Calls that arrive together share one import. A failed one is forgotten, so that a later call tries again.
	private async ValueTask<IJSObjectReference?> GetModuleAsync(CancellationToken cancellationToken)
	{
		if (_disposed)
		{
			return null;
		}

		Task<IJSObjectReference?> loading = _loading ??= LoadAsync();

		try
		{
			return await loading.WaitAsync(cancellationToken).ConfigureAwait(true);
		}
		finally
		{
			if (loading.IsCompleted && _module is null && ReferenceEquals(_loading, loading))
			{
				_loading = null;
			}
		}
	}

	private async Task<IJSObjectReference?> LoadAsync()
	{
		try
		{
			_module = await runtime.InvokeAsync<IJSObjectReference>("import", KitSupport.SCRIPT_PATH).ConfigureAwait(true);
		}
		catch (Exception exception) when (IsUnavailable(exception, CancellationToken.None))
		{
			return null;
		}

		try
		{
			_self = DotNetObjectReference.Create(this);
			_watcher = await _module.InvokeAsync<IJSObjectReference?>("watchStorage", _self, KEY_PREFIX).ConfigureAwait(true);
		}
		catch (Exception exception) when (IsUnavailable(exception, CancellationToken.None))
		{
			// Changes of other tabs go unnoticed.
		}

		if (_disposed)
		{
			await ReleaseAsync().ConfigureAwait(true);
			return null;
		}

		return _module;
	}

	private async ValueTask ReleaseAsync()
	{
		IJSObjectReference? watcher = Interlocked.Exchange(ref _watcher, null);
		IJSObjectReference? module = Interlocked.Exchange(ref _module, null);

		try
		{
			if (watcher is not null)
			{
				await watcher.InvokeVoidAsync("dispose").ConfigureAwait(true);
				await watcher.DisposeAsync().ConfigureAwait(true);
			}

			if (module is not null)
			{
				await module.DisposeAsync().ConfigureAwait(true);
			}
		}
		catch (Exception exception) when (IsUnavailable(exception, CancellationToken.None))
		{
			// The page is gone, and the listener with it.
		}

		_self?.Dispose();
	}
}
