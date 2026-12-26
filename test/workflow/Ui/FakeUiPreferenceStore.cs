// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Keeps preferences in memory as their JSON, and notes what was read and written. A test can make it fail the way a
/// store of a host may.
/// </summary>
internal sealed class FakeUiPreferenceStore : IUiPreferenceStore
{
	/// <inheritdoc/>
	public event EventHandler<UiPreferenceChangedEventArgs>? Changed;

	/// <summary>Gets the JSON of each preference by <c>{namespace}.{name}</c>.</summary>
	public ConcurrentDictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the preferences that were read, in order.</summary>
	public ConcurrentQueue<string> Reads { get; } = new();

	/// <summary>Gets the preferences that were written, with their JSON, in order.</summary>
	public ConcurrentQueue<(string Key, string Json)> Writes { get; } = new();

	/// <summary>Gets or sets whether every read fails.</summary>
	public bool FailReads { get; set; }

	/// <summary>Gets or sets whether every write fails.</summary>
	public bool FailWrites { get; set; }

	/// <summary>Gets or sets what every read waits for before it answers with nothing, whatever its token says.</summary>
	public Task? HeldReads { get; set; }

	/// <inheritdoc/>
	public ValueTask<T?> GetAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		cancellationToken.ThrowIfCancellationRequested();
		string name = NameOf(key);
		Reads.Enqueue(name);

		if (HeldReads is { } held)
		{
			return AnswerNothingAfterAsync<T>(held);
		}

		if (FailReads)
		{
			throw new InvalidOperationException("The store cannot be read.");
		}

		if (!Values.TryGetValue(name, out string? json))
		{
			return ValueTask.FromResult<T?>(default);
		}

		try
		{
			return ValueTask.FromResult(JsonSerializer.Deserialize(json, key.TypeInfo));
		}
		catch (JsonException)
		{
			return ValueTask.FromResult<T?>(default);
		}
	}

	/// <inheritdoc/>
	public ValueTask SetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		cancellationToken.ThrowIfCancellationRequested();

		if (FailWrites)
		{
			throw new InvalidOperationException("The store takes nothing.");
		}

		string name = NameOf(key);
		string json = JsonSerializer.Serialize(value, key.TypeInfo);
		Values[name] = json;
		Writes.Enqueue((name, json));
		Changed?.Invoke(this, new UiPreferenceChangedEventArgs(key.Namespace, key.Name, removed: false, external: false));

		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public ValueTask RemoveAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		cancellationToken.ThrowIfCancellationRequested();

		Values.TryRemove(NameOf(key), out _);
		Changed?.Invoke(this, new UiPreferenceChangedEventArgs(key.Namespace, key.Name, removed: true, external: false));

		return ValueTask.CompletedTask;
	}

	private static async ValueTask<T?> AnswerNothingAfterAsync<T>(Task held)
	{
		await held.ConfigureAwait(false);

		return default;
	}

	private static string NameOf<T>(UiPreferenceKey<T> key) => $"{key.Namespace}.{key.Name}";
}

/// <summary>
/// A store that also tells whether it keeps what it is given, as the default store of the kit does. It takes nothing,
/// the way full storage does, and can say that its storage is blocked.
/// </summary>
internal sealed class RefusingUiPreferenceStore : IUiPreferenceStore, IUiPreferencePersistence
{
	private readonly FakeUiPreferenceStore _values = new();

	/// <inheritdoc/>
	public event EventHandler<UiPreferenceChangedEventArgs>? Changed
	{
		add => _values.Changed += value;
		remove => _values.Changed -= value;
	}

	/// <summary>Gets or sets whether the storage can be reached.</summary>
	public bool Available { get; set; } = true;

	/// <inheritdoc/>
	public ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(Available);

	/// <inheritdoc/>
	public async ValueTask<bool> TrySetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default)
	{
		await SetAsync(key, value, cancellationToken).ConfigureAwait(false);

		return false;
	}

	/// <inheritdoc/>
	public ValueTask<T?> GetAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default) => _values.GetAsync(key, cancellationToken);

	/// <inheritdoc/>
	public ValueTask SetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default) => _values.SetAsync(key, value, cancellationToken);

	/// <inheritdoc/>
	public ValueTask RemoveAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default) => _values.RemoveAsync(key, cancellationToken);
}
