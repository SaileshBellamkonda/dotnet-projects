// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>A facility of the tests: a named thing that can be disposed asynchronously and records when.</summary>
/// <param name="name">The name that identifies it in the log.</param>
/// <param name="log">The log that receives <c>dispose:name</c>.</param>
internal class LoggedFacility(string name, EventLog log) : IAsyncDisposable
{
	/// <summary>Gets the name.</summary>
	public string Name { get; } = name;

	/// <summary>Gets or sets what the disposal does before it records itself.</summary>
	public Func<Task>? OnDispose { get; set; }

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (OnDispose is { } onDispose)
		{
			await onDispose().ConfigureAwait(false);
		}

		log.Add($"dispose:{Name}");
	}
}

/// <summary>The first asynchronously disposed facility type of the tests.</summary>
/// <param name="name">The name that identifies it in the log.</param>
/// <param name="log">The log that receives <c>dispose:name</c>.</param>
internal sealed class FacilityOne(string name, EventLog log) : LoggedFacility(name, log);

/// <summary>The second asynchronously disposed facility type of the tests.</summary>
/// <param name="name">The name that identifies it in the log.</param>
/// <param name="log">The log that receives <c>dispose:name</c>.</param>
internal sealed class FacilityTwo(string name, EventLog log) : LoggedFacility(name, log);

/// <summary>The third asynchronously disposed facility type of the tests.</summary>
/// <param name="name">The name that identifies it in the log.</param>
/// <param name="log">The log that receives <c>dispose:name</c>.</param>
internal sealed class FacilityThree(string name, EventLog log) : LoggedFacility(name, log);

/// <summary>A facility of the tests that is disposed synchronously.</summary>
/// <param name="name">The name that identifies it in the log.</param>
/// <param name="log">The log that receives <c>dispose:name</c>.</param>
internal sealed class SyncFacility(string name, EventLog log) : IDisposable
{
	/// <inheritdoc/>
	public void Dispose() => log.Add($"dispose:{name}");
}

/// <summary>A facility that nobody disposes.</summary>
internal sealed class PlainFacility
{
}

/// <summary>A second facility type, to ask a lease for two things.</summary>
internal sealed class OtherFacility
{
}

/// <summary>A capability provider of the tests that runs a delegate.</summary>
/// <typeparam name="T">The facility.</typeparam>
/// <param name="provide">What the provider does when it is asked.</param>
internal sealed class DelegateProvider<T>(Func<DeviceCapabilityContext, CancellationToken, ValueTask<T?>> provide) : IDeviceCapabilityProvider<T>
	where T : class
{
	private int _calls;

	/// <summary>Gets how many times the provider was asked.</summary>
	public int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	public ValueTask<T?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _calls);
		return provide(context, cancellationToken);
	}
}

/// <summary>A registry backed by lists, in the order they were added.</summary>
internal sealed class ListCapabilityRegistry : IDeviceCapabilityRegistry
{
	private readonly Dictionary<Type, object> _providers = [];

	/// <summary>Gets or sets an exception to throw when the providers are listed, as a container does that cannot create one.</summary>
	public Exception? ListingFails { get; set; }

	/// <summary>Adds a provider after the ones already added for the facility.</summary>
	/// <typeparam name="T">The facility.</typeparam>
	/// <param name="provider">The provider.</param>
	/// <returns>The provider.</returns>
	public IDeviceCapabilityProvider<T> Add<T>(IDeviceCapabilityProvider<T> provider)
		where T : class
	{
		if (!_providers.TryGetValue(typeof(T), out object? list))
		{
			list = new List<IDeviceCapabilityProvider<T>>();
			_providers[typeof(T)] = list;
		}

		((List<IDeviceCapabilityProvider<T>>)list).Add(provider);
		return provider;
	}

	/// <inheritdoc/>
	public IReadOnlyList<IDeviceCapabilityProvider<T>> GetProviders<T>()
		where T : class
	{
		if (ListingFails is not null)
		{
			throw ListingFails;
		}

		return _providers.TryGetValue(typeof(T), out object? list) ? [.. (List<IDeviceCapabilityProvider<T>>)list] : [];
	}
}

/// <summary>A transport that does nothing, for a lease whose providers never touch it.</summary>
internal sealed class IdleTransport : IDeviceTransport
{
	/// <inheritdoc/>
	public bool IsAlive => true;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	/// <inheritdoc/>
	public string ReadAvailable() => string.Empty;

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>The observer of the tests: keeps what the facilities reported.</summary>
internal sealed class RecordingCapabilityEvents : ICapabilityEvents
{
	private readonly Lock _gate = new();

	private readonly List<string> _events = [];

	/// <summary>Gets a snapshot of the events, in order, as <c>provider:Type</c> or <c>dispose:Type</c>.</summary>
	public IReadOnlyList<string> Events
	{
		get
		{
			lock (_gate)
			{
				return [.. _events];
			}
		}
	}

	/// <inheritdoc/>
	public void ProviderFailed(string exceptionType) => Add($"provider:{exceptionType}");

	/// <inheritdoc/>
	public void FacilityDisposeFailed(string exceptionType) => Add($"dispose:{exceptionType}");

	private void Add(string text)
	{
		lock (_gate)
		{
			_events.Add(text);
		}
	}
}
