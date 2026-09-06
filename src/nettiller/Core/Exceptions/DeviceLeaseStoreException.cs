// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The lease store behind the lease coordinator could not be reached, so no lease was granted.
/// </summary>
/// <remarks>
/// <para>
/// Raised by a coordinator that keeps its leases in an <see cref="IDeviceLeaseStore"/> when the store fails (any exception but a cancellation) and the request asks to
/// <see cref="DeviceLeaseFailurePolicy.FailClosed"/>: an operation that changes a device must not run without a lease. A request that asks to <see cref="DeviceLeaseFailurePolicy.FailOpen"/> is granted a lease under the
/// limit of the local process instead and does not see this exception. It is distinct from
/// <see cref="DeviceBusyException"/>, which says that the store answered and the slots were taken. The NetTiller client
/// asks for <see cref="DeviceLeaseFailurePolicy.FailOpen"/> for the operations that only read (a configuration read, a
/// probe, a detection of the device type) and for <see cref="DeviceLeaseFailurePolicy.FailClosed"/> for every other
/// operation (a command, a configuration send, a file transfer, an operation of the caller's own, a session the caller
/// holds), so a client call raises this exception only for the other operations.
/// </para>
/// <para>
/// The exception describes the store, not a fault of the device, and it is retriable. Its message is fixed and carries no inner exception, because the exception of a store can name hosts or credentials of the store
/// and exception text reaches logs and workflow history; the bounded type name of the cause is logged by the coordinator.
/// </para>
/// </remarks>
public class DeviceLeaseStoreException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceLeaseStoreException"/> class.</summary>
	public DeviceLeaseStoreException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceLeaseStoreException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceLeaseStoreException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceLeaseStoreException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceLeaseStoreException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
