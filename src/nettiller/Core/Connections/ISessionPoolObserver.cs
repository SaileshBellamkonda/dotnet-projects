// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Why the pool closed a session on its own.
/// </summary>
internal enum SessionPoolEviction
{
	/// <summary>The session was idle for longer than the idle timeout.</summary>
	IdleTimeout = 0,

	/// <summary>The session lived longer than the maximum lifetime.</summary>
	Lifetime = 1,

	/// <summary>The device closed the connection of the idle session.</summary>
	Closed = 2,

	/// <summary>The pool was full and the session was the one that had been idle longest.</summary>
	Capacity = 3,

	/// <summary>A call needed a slot of the device and the idle session held it for other credentials.</summary>
	DeviceSlot = 4,

	/// <summary>The client was disposed.</summary>
	Disposed = 5,

	/// <summary>The session did not answer the health check of a reuse.</summary>
	HealthCheck = 6,

	/// <summary>The device slot of the session was lost.</summary>
	LeaseLost = 7,
}

/// <summary>
/// Told what the pool does, so that the telemetry and the health counters see it. The methods are called outside the locks of the pool and must not throw or block.
/// </summary>
internal interface ISessionPoolObserver
{
	/// <summary>A call took a pooled session and it passed the health check.</summary>
	/// <param name="deviceType">The device type.</param>
	void Hit(string deviceType);

	/// <summary>A call found no pooled session it could use and connects anew.</summary>
	/// <param name="deviceType">The device type.</param>
	void Miss(string deviceType);

	/// <summary>The pool closed a session on its own.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="reason">Why.</param>
	void Evicted(string deviceType, SessionPoolEviction reason);

	/// <summary>A session came back from a call and was closed instead of pooled.</summary>
	/// <param name="deviceType">The device type.</param>
	void Discarded(string deviceType);

	/// <summary>A pooled session did not answer the health check of a reuse.</summary>
	/// <param name="deviceType">The device type.</param>
	void HealthCheckFailed(string deviceType);

	/// <summary>A sweep of the pool failed: something a close or an observer did threw, so the sessions the sweep had taken out of the pool may still be open.</summary>
	/// <param name="exception">What the sweep threw; an observer reports only its type name, never its text.</param>
	void SweepFailed(Exception exception);

	/// <summary>The number of idle sessions changed.</summary>
	/// <param name="delta">Plus one when a session was pooled, minus one when it left the pool.</param>
	void IdleChanged(int delta);

	/// <summary>The number of sessions that a call holds changed.</summary>
	/// <param name="delta">Plus one when a call got a session, minus one when it gave it back.</param>
	void InUseChanged(int delta);
}
