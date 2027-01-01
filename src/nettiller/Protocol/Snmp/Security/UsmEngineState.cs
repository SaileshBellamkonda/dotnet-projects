// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>What the manager knows of one authoritative engine: its identifier, boots and time (RFC 3414 sections 2.3 and 3.2 step 7b).</summary>
/// <remarks>Instances are safe to use from several threads.</remarks>
internal sealed class UsmEngineState
{
	// RFC 3414 section 2.2.3.
	private const int WINDOW_SECONDS = 150;

	private readonly Lock _gate = new();

	private readonly TimeProvider _timeProvider;

	private byte[] _engineId = [];

	private int _boots;

	// latestReceivedEngineTime: the highest time taken from a verified message of these boots, and when it arrived.
	private int _latest;

	private long? _receivedAt;

	/// <summary>Initializes the state of an engine that is not known yet.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	public UsmEngineState(TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);
		_timeProvider = timeProvider;
	}

	/// <summary>Gets the engine identifier, empty while unknown.</summary>
	public ReadOnlyMemory<byte> EngineId
	{
		get
		{
			lock (_gate)
			{
				return _engineId;
			}
		}
	}

	/// <summary>Gets the engine boots.</summary>
	public int Boots => Now.Boots;

	/// <summary>Gets the notion of the engine time now.</summary>
	public int Time => Now.Time;

	/// <summary>Gets the boots and the time of one moment.</summary>
	public (int Boots, int Time) Now
	{
		get
		{
			lock (_gate)
			{
				return (_boots, TimeUnderLock());
			}
		}
	}

	/// <summary>Gets a value indicating whether a time of the engine has been taken.</summary>
	public bool IsSynchronized
	{
		get
		{
			lock (_gate)
			{
				return _receivedAt is not null;
			}
		}
	}

	/// <summary>Takes an engine identifier; a new one starts with boots and time zero.</summary>
	public void Learn(ReadOnlySpan<byte> engineId)
	{
		lock (_gate)
		{
			if (engineId.SequenceEqual(_engineId))
			{
				return;
			}

			_engineId = engineId.ToArray();
			_boots = 0;
			_latest = 0;
			_receivedAt = null;
		}
	}

	/// <summary>Applies the time of a message whose code was verified, and tells whether it is inside the window.</summary>
	/// <remarks>The caller verifies the code first: nothing unauthenticated may move the time.</remarks>
	public bool TryAccept(int boots, int time)
	{
		lock (_gate)
		{
			if (boots > _boots || (boots == _boots && time > _latest))
			{
				_boots = boots;
				_latest = time;
				_receivedAt = _timeProvider.GetTimestamp();
			}

			return _boots != int.MaxValue && boots == _boots && time >= TimeUnderLock() - WINDOW_SECONDS;
		}
	}

	private int TimeUnderLock() =>
		_receivedAt is { } received ? (int)Math.Min(int.MaxValue, _latest + (long)_timeProvider.GetElapsedTime(received).TotalSeconds) : 0;
}
