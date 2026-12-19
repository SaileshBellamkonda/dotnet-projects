// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// The facilities of one device lease: asks the registered providers, keeps what they return, and disposes it when the lease ends.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order and caching.</b> A facility is resolved the first time it is asked for. The providers are asked in registration order and the first that returns a value wins; a provider that returns
/// <see langword="null"/> declines. The answer, including "no provider offers it", is kept for the life of the lease, so the same instance is returned afterwards and a provider is never asked twice for one lease. A
/// cancelled or failed resolution is not kept, so the next request asks again.
/// </para>
/// <para>
/// <b>Concurrency and cycles.</b> Requests from outside the providers take turns (one resolution at a time per lease, so two callers never resolve the same facility twice and two resolutions never wait for each other).
/// A provider that asks the lease for another facility does so through its <see cref="DeviceCapabilityContext"/>, which carries the facilities being provided; a request for one of them is a cycle and fails with an
/// <see cref="InvalidOperationException"/> at once.
/// </para>
/// <para>
/// <b>Failures.</b> An <see cref="OperationCanceledException"/> caused by the token of the request passes through unchanged. Any other exception of a provider, or of the container that creates it, becomes a
/// <see cref="NetTillerException"/> with the fixed text <see cref="PROVIDER_FAILED_MESSAGE"/> and the <see cref="NetTillerFailureKind"/>, retriability and state impact of the first NetTiller failure in the chain (unclassified
/// when there is none); its inner exception is a stand-in that carries the type names and the stack trace of the original, never a message a plugin or a device wrote.
/// </para>
/// <para>
/// <b>Disposal.</b> <see cref="DisposeAsync"/> runs after the connection has been closed. It disposes the facilities that implement <see cref="IAsyncDisposable"/> or <see cref="IDisposable"/> in the reverse order of their
/// creation, each bounded by the close bound of the connection, and never throws: a facility that fails or hangs is reported and left behind, so the slot of the device is released.
/// </para>
/// </remarks>
internal sealed class LeaseCapabilities : IAsyncDisposable
{
	/// <summary>The fixed text of a failure of a capability provider.</summary>
	internal const string PROVIDER_FAILED_MESSAGE = "A capability provider failed while it was asked for a facility of the device lease.";

	/// <summary>The fixed text of a request that leads back to a facility that is being provided.</summary>
	internal const string CYCLE_MESSAGE = "The capability request is circular: a provider asked, directly or through others, for the facility it is providing.";

	private readonly IDeviceCapabilityRegistry _registry;

	private readonly BoundedCloser _closer;

	private readonly ICapabilityEvents _events;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The semaphore holds no unmanaged resource while its wait handle is not used. Disposing it would make a caller that is still resolving fail when it releases the turn, after the lease ended.")]
	private readonly SemaphoreSlim _turn = new(1, 1);

	private readonly Lock _state = new();

	private readonly Dictionary<Type, Task<object?>> _resolved = [];

	private readonly List<object> _owned = [];

	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="LeaseCapabilities"/> class.</summary>
	/// <param name="registry">The providers.</param>
	/// <param name="deviceType">The device type of the lease.</param>
	/// <param name="protocol">The description of the session protocol that opened the lease.</param>
	/// <param name="transport">The transport of the CLI session of the lease.</param>
	/// <param name="closer">The bound for disposing a facility.</param>
	/// <param name="events">The observer of provider failures and failed disposals, or <see langword="null"/> for none.</param>
	/// <param name="endpoint">The endpoint of an endpoint lease, or <see langword="null"/> for a command-line lease.</param>
	/// <param name="logger">The logger that providers get, or <see langword="null"/> for none.</param>
	/// <param name="timeProvider">The clock that providers get, or <see langword="null"/> for the system clock.</param>
	/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
	internal LeaseCapabilities(IDeviceCapabilityRegistry registry, string deviceType, TransportDescriptor protocol, IDeviceTransport transport, BoundedCloser closer, ICapabilityEvents? events = null,
#pragma warning disable GBNP0003 // the lease of an endpoint carries its experimental description
		ResolvedEndpoint? endpoint = null, ILogger? logger = null, TimeProvider? timeProvider = null)
#pragma warning restore GBNP0003
	{
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(protocol);
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentNullException.ThrowIfNull(closer);

		_registry = registry;
		_closer = closer;
		_events = events ?? ICapabilityEvents.None;
		DeviceType = deviceType;
		Protocol = protocol;
		Transport = transport;
		Endpoint = endpoint;
		Logger = logger ?? NullLogger.Instance;
		TimeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Gets the device type of the lease.</summary>
	/// <value>The device type the driver registry resolved.</value>
	internal string DeviceType { get; }

	/// <summary>Gets the description of the session protocol that opened the lease.</summary>
	/// <value>The descriptor of the session protocol of the credential domain.</value>
	internal TransportDescriptor Protocol { get; }

	/// <summary>Gets the transport of the CLI session of the lease.</summary>
	/// <value>The transport that was opened for the lease.</value>
	internal IDeviceTransport Transport { get; }

#pragma warning disable GBNP0003 // the lease of an endpoint carries its experimental description
	internal ResolvedEndpoint? Endpoint { get; }
#pragma warning restore GBNP0003

	internal ILogger Logger { get; }

	internal TimeProvider TimeProvider { get; }

	/// <summary>Gets how many facilities the lease owns now.</summary>
	/// <value>The number of facilities that were returned by a provider and are not disposed yet.</value>
	internal int OwnedCount
	{
		get
		{
			lock (_state)
			{
				return _owned.Count;
			}
		}
	}

	/// <summary>Resolves a facility for a caller outside the providers.</summary>
	/// <typeparam name="T">The facility.</typeparam>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the facility, or <see langword="null"/> when no provider offers it for this lease.</returns>
	/// <exception cref="ObjectDisposedException">The capabilities are disposed.</exception>
	/// <exception cref="NetTillerException">A provider failed; see the remarks of the class.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async ValueTask<T?> GetAsync<T>(CancellationToken cancellationToken)
		where T : class
	{
		ThrowIfDisposed();

		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			return await ResolveCoreAsync<T>([], cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = _turn.Release();
		}
	}

	/// <summary>Resolves a facility for a provider that is being asked for another one.</summary>
	/// <typeparam name="T">The facility.</typeparam>
	/// <param name="chain">The facilities being provided on the way to this request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the facility, or <see langword="null"/> when no provider offers it for this lease.</returns>
	/// <exception cref="InvalidOperationException">The request leads back to a facility in <paramref name="chain"/>.</exception>
	/// <exception cref="ObjectDisposedException">The capabilities are disposed.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal ValueTask<T?> ResolveAsync<T>(Type[] chain, CancellationToken cancellationToken)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(chain);
		ThrowIfDisposed();

		return ResolveCoreAsync<T>(chain, cancellationToken);
	}

	/// <summary>Disposes the facilities the lease owns, newest first.</summary>
	/// <returns>A task that completes when every facility is disposed or abandoned. It never throws and a second call does nothing.</returns>
	public async ValueTask DisposeAsync()
	{
		List<object> owned;
		lock (_state)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			owned = [.. _owned];
			_owned.Clear();
		}

		owned.Reverse();
		foreach (object facility in owned)
		{
			await DisposeFacilityAsync(facility).ConfigureAwait(false);
		}
	}

	private async ValueTask<T?> ResolveCoreAsync<T>(Type[] chain, CancellationToken cancellationToken)
		where T : class
	{
		Type key = typeof(T);
		if (Array.IndexOf(chain, key) >= 0)
		{
			throw new InvalidOperationException(CYCLE_MESSAGE);
		}

		TaskCompletionSource<object?>? source = null;
		Task<object?> pending;
		lock (_state)
		{
			if (_resolved.TryGetValue(key, out Task<object?>? known))
			{
				pending = known;
			}
			else
			{
				source = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
				pending = source.Task;
				_resolved[key] = pending;
			}
		}

		if (source is null)
		{
			return (T?)await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		try
		{
			T? facility = await AskProvidersAsync<T>([.. chain, key], cancellationToken).ConfigureAwait(false);
			bool keep = true;
			lock (_state)
			{
				if (_disposed)
				{
					keep = false;
				}
				else if (facility is not null)
				{
					_owned.Add(facility);
				}
			}

			if (!keep)
			{
				if (facility is not null)
				{
					await DisposeFacilityAsync(facility).ConfigureAwait(false);
				}

				throw new ObjectDisposedException(nameof(LeaseCapabilities));
			}

			_ = source.TrySetResult(facility);
			return facility;
		}
		catch (Exception ex)
		{
			lock (_state)
			{
				_ = _resolved.Remove(key);
			}

			// The waiters see the same failure; observing it here keeps a request nobody else made from raising an unobserved task exception.
			_ = source.TrySetException(ex);
			_ = source.Task.Exception;
			throw;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A provider is plugin code: whatever it throws is reported as a failure of the provider, with fixed text.")]
	private async ValueTask<T?> AskProvidersAsync<T>(Type[] chain, CancellationToken cancellationToken)
		where T : class
	{
		try
		{
			LeaseCapabilityContext context = new(this, chain);
			foreach (IDeviceCapabilityProvider<T> provider in _registry.GetProviders<T>())
			{
				T? facility = await provider.TryProvideAsync(context, cancellationToken).ConfigureAwait(false);
				if (facility is not null)
				{
					return facility;
				}
			}

			return null;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			throw Failure(ex);
		}
	}

	/// <summary>Turns the failure of a provider into the exception the caller gets.</summary>
	private NetTillerException Failure(Exception exception)
	{
		if (exception is NetTillerException { Message: PROVIDER_FAILED_MESSAGE } wrapped)
		{
			return wrapped;
		}

		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(exception);
		_events.ProviderFailed(diagnostic.ExceptionType);
		return new NetTillerException(PROVIDER_FAILED_MESSAGE, new SanitizedFailureException(diagnostic.ToString(), exception.StackTrace))
		{
			FailureKind = diagnostic.FailureKind,
			IsRetriable = diagnostic.IsRetriable,
			DeviceStateImpact = diagnostic.StateImpact,
		};
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a facility that fails to dispose is reported and left behind.")]
	private async ValueTask DisposeFacilityAsync(object facility)
	{
		try
		{
			bool finished = await _closer.RunAsync(() => Task.Run(() => DisposeNowAsync(facility), CancellationToken.None)).ConfigureAwait(false);
			if (!finished)
			{
				_events.FacilityDisposeFailed("Abandoned");
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_events.FacilityDisposeFailed(DeviceExceptionSanitizer.Describe(ex).ExceptionType);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: the failure of a facility to dispose is reported through the lease events, which name its type only, and is not passed on.")]
	private async Task DisposeNowAsync(object facility)
	{
		try
		{
			switch (facility)
			{
				case IAsyncDisposable asyncDisposable:
					await asyncDisposable.DisposeAsync().ConfigureAwait(false);
					break;
				case IDisposable disposable:
					disposable.Dispose();
					break;
				default:
					break;
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_events.FacilityDisposeFailed(DeviceExceptionSanitizer.Describe(ex).ExceptionType);
		}
	}

	private void ThrowIfDisposed()
	{
		lock (_state)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
		}
	}
}
