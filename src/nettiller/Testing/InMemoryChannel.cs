// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; this package implements it in memory.

namespace GoldBull.NetTiller.Testing;

/// <summary>The client end of an <see cref="InMemoryChannelPair"/>.</summary>
internal sealed class InMemoryChannel(InMemoryChannelPair pair, DeviceChannelKind kind, Stream stream, Stream? errorStream) : IDeviceChannel
{
	public DeviceChannelKind Kind => kind;

	public Stream Stream => stream;

	public Stream? ErrorStream => errorStream;

	public ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default)
	{
		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled(cancellationToken);
		}

		pair.CompleteClientWriting();
		return ValueTask.CompletedTask;
	}

	public ValueTask<DeviceChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default) => new(pair.ExitTask.WaitAsync(cancellationToken));

	public ValueTask DisposeAsync()
	{
		pair.CloseClient();
		return ValueTask.CompletedTask;
	}
}
