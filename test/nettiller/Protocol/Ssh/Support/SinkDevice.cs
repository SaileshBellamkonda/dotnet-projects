// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FxSsh.Services;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>A command that counts what it is sent, can stop consuming it, and notes how much had arrived when the end of the input did.</summary>
internal sealed class SinkDevice : IDisposable
{
	internal const string COMMAND = "sink";

	private readonly ManualResetEventSlim _open = new(initialState: false);

	private readonly TaskCompletionSource _endOfInput = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private long _received;

	private long _receivedBeforeEndOfInput = -1;

	/// <summary>Gets a task that completes when the end of the input arrived.</summary>
	/// <value>The task.</value>
	internal Task EndOfInput => _endOfInput.Task;

	/// <summary>Gets the bytes received so far.</summary>
	/// <value>The number of bytes.</value>
	internal long Received => Interlocked.Read(ref _received);

	/// <summary>Gets the bytes that had arrived when the end of the input did.</summary>
	/// <value>The number of bytes, or -1 while the end of the input has not arrived.</value>
	internal long ReceivedBeforeEndOfInput => Interlocked.Read(ref _receivedBeforeEndOfInput);

	/// <summary>Offers the exec requests of the server to this device.</summary>
	/// <param name="channel">The channel of the request.</param>
	/// <param name="command">The command text.</param>
	/// <param name="cancellationToken">A token that ends with the server.</param>
	/// <returns><see langword="true"/> when the command is the sink.</returns>
	internal bool Handle(SessionChannel channel, string command, CancellationToken cancellationToken)
	{
		if (!string.Equals(command, COMMAND, StringComparison.Ordinal))
		{
			return false;
		}

		channel.DataReceived += (_, data) =>
		{
			// Holding the handler stops the server from reading the channel, so the window of the client fills.
			_open.Wait(cancellationToken);
			_ = Interlocked.Add(ref _received, data.Length);
		};
		channel.EofReceived += (_, _) =>
		{
			_ = Interlocked.Exchange(ref _receivedBeforeEndOfInput, Interlocked.Read(ref _received));
			_ = _endOfInput.TrySetResult();
		};
		return true;
	}

	/// <summary>Lets the device consume again.</summary>
	internal void Open() => _open.Set();

	/// <inheritdoc/>
	public void Dispose()
	{
		_open.Set();
		_open.Dispose();
	}
}
