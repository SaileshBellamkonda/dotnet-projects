// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// What the work of one operation is given.
/// </summary>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class DeviceOperationScope
{
	private readonly DeviceEndpointLease _lease;

	private int _writeSent;

	private IOperationTranscript? _transcript;

	internal DeviceOperationScope(DeviceOperationContext context, DeviceEndpointLease lease, TimeProvider timeProvider, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(lease);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(logger);

		Context = context;
		_lease = lease;
		TimeProvider = timeProvider;
		Logger = logger;
	}

	/// <summary>Gets the operation as the filters, policies and hooks see it.</summary>
	public DeviceOperationContext Context { get; }

	/// <summary>Gets the endpoint of the operation.</summary>
	public ResolvedEndpoint Endpoint => _lease.Endpoint;

	/// <summary>Gets a value indicating whether the operation is a dry run.</summary>
	public bool IsDryRun => Context.IsDryRun;

	/// <summary>Gets the clock of the operation.</summary>
	public TimeProvider TimeProvider { get; }

	/// <summary>Gets the logger of the operation.</summary>
	public ILogger Logger { get; }

	/// <summary>Gets the handle that records the messages of the operation in the transcript of the lease.</summary>
	/// <value>A handle whose <see cref="IOperationTranscript.IsRecording"/> is <see langword="false"/> when no transcript sink is registered.</value>
	public IOperationTranscript Transcript => _transcript ??= _lease.Transcript?.For(Context.OperationName!) ?? OperationTranscript.None.Instance;

	internal bool WriteSent => Volatile.Read(ref _writeSent) != 0;

	/// <summary>Records that a write is about to leave: call it immediately before the first byte of a write is sent. A later failure then means that the state of the device is not known.</summary>
	public void NoteWriteSent() => Volatile.Write(ref _writeSent, 1);

	/// <summary>Gets the connection object of the package of the protocol, which the lease of the operation owns.</summary>
	/// <typeparam name="T">The type of the connection, or a type that it implements.</typeparam>
	/// <returns>The connection.</returns>
	/// <exception cref="InvalidOperationException">The connection is not a <typeparamref name="T"/>.</exception>
	public T Connection<T>()
		where T : class => _lease.Connection<T>();

	/// <summary>Gets a facility of the connection of the operation.</summary>
	/// <typeparam name="T">The facility.</typeparam>
	/// <param name="cancellationToken">A token to cancel the request.</param>
	/// <returns>The facility, or <see langword="null"/> when no provider offers it.</returns>
	public ValueTask<T?> GetCapabilityAsync<T>(CancellationToken cancellationToken = default)
		where T : class => _lease.GetCapabilityAsync<T>(cancellationToken);
}
