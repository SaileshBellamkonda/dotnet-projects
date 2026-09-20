// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// A transport of no package that counts how it is used: the transport of a lease the provider under test must not serve.
/// </summary>
/// <remarks>A capability provider must not read or write through the transport of the lease, because it belongs to the CLI session; this one shows whether it did.</remarks>
internal sealed class RecordingContractTransport : IDeviceTransport
{
	private int _calls;

	/// <summary>Gets the number of calls made to the transport.</summary>
	/// <value>A count.</value>
	internal int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	public bool IsAlive
	{
		get
		{
			_ = Interlocked.Increment(ref _calls);
			return true;
		}
	}

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _calls);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		_ = Interlocked.Increment(ref _calls);
		return string.Empty;
	}

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _calls);
		return ValueTask.FromResult(false);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		_ = Interlocked.Increment(ref _calls);
		return ValueTask.CompletedTask;
	}
}
