// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; this package implements it in memory.

namespace GoldBull.NetTiller.Testing;

/// <summary>An <see cref="IDeviceChannelProvider"/> that opens channels of an <see cref="InMemoryChannelPair"/>, so that a protocol package is tested without a device.</summary>
/// <param name="onOpen">The server side: it receives the request and the pair of each channel that is opened. It runs before <see cref="OpenAsync"/> returns,
/// so a server that waits for the client starts its own task.</param>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public sealed class InMemoryChannelProvider(Action<DeviceChannelRequest, InMemoryChannelPair>? onOpen = null) : IDeviceChannelProvider
{
	private readonly Lock _gate = new();

	private readonly HashSet<InMemoryChannelPair> _open = [];

	private long _bytesSent;

	private int _reserved;

	private bool _lost;

	/// <summary>Gets what the provider can open: a kind that is switched off is refused.</summary>
	/// <value>Every kind and 8 channels, unless set.</value>
	public DeviceChannelCapabilities Capabilities { get; init; } = new() { SupportsCommand = true, SupportsService = true, SupportsForward = true, MaxConcurrentChannels = 8 };

	/// <summary>Gets the clock of the channels.</summary>
	/// <value>The system clock, unless set.</value>
	public TimeProvider Clock { get; init; } = TimeProvider.System;

	/// <summary>Gets how long each written part takes to arrive.</summary>
	/// <value>Zero, unless set.</value>
	public TimeSpan Latency { get; init; }

	/// <summary>Gets the faults of each channel.</summary>
	/// <value>None, unless set.</value>
	public ChannelFaultPlan Faults { get; init; } = ChannelFaultPlan.Empty;

	/// <summary>Gets the number of channels that are open.</summary>
	/// <value>The number.</value>
	public int OpenChannelCount => Volatile.Read(ref _reserved);

	/// <summary>Gets the number of bytes that the clients of all channels have written.</summary>
	/// <value>The number.</value>
	public long BytesSent => Interlocked.Read(ref _bytesSent);

	/// <inheritdoc/>
	public ValueTask<IDeviceChannel> OpenAsync(DeviceChannelRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		try
		{
			return ValueTask.FromResult(Open(request, cancellationToken));
		}
		catch (Exception exception) when (exception is ArgumentException or NetTillerException)
		{
			return ValueTask.FromException<IDeviceChannel>(exception);
		}
		catch (OperationCanceledException)
		{
			return ValueTask.FromCanceled<IDeviceChannel>(cancellationToken);
		}
	}

	/// <summary>Loses the connection: every open channel fails, and no channel is opened after it.</summary>
	public void LoseConnection()
	{
		InMemoryChannelPair[] open;
		lock (_gate)
		{
			_lost = true;
			open = [.. _open];
		}

		foreach (InMemoryChannelPair pair in open)
		{
			pair.LoseConnection();
		}
	}

	private IDeviceChannel Open(DeviceChannelRequest request, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException(string.Join(' ', problems), nameof(request));
		}

		bool supported = request.Kind switch
		{
			DeviceChannelKind.Command => Capabilities.SupportsCommand,
			DeviceChannelKind.Service => Capabilities.SupportsService,
			_ => Capabilities.SupportsForward,
		};
		if (!supported)
		{
			throw new DeviceUnsupportedException($"The in-memory provider was set up without {request.Kind} channels.");
		}

		InMemoryChannelPair? pair = null;
		lock (_gate)
		{
			if (_lost)
			{
				throw new DeviceConnectionException("The in-memory connection was lost.");
			}

			if (_reserved >= Capabilities.MaxConcurrentChannels)
			{
				throw new DeviceBusyException("Every channel of the in-memory connection is in use.");
			}

			_reserved++;
			pair = new InMemoryChannelPair(request.Kind, request.MaxBufferedBytes, Clock, Latency, Faults, sent: count => Interlocked.Add(ref _bytesSent, count), closed: () => Release(pair!));
			_ = _open.Add(pair);
		}

		try
		{
			onOpen?.Invoke(request, pair);
		}
		catch
		{
			pair.CloseClient();
			throw;
		}

		return pair.Channel;
	}

	private void Release(InMemoryChannelPair pair)
	{
		lock (_gate)
		{
			if (_open.Remove(pair))
			{
				_reserved--;
			}
		}
	}
}
