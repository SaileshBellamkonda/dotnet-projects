// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A connector whose target can change, refuse or be held, and which counts the attempts.</summary>
internal sealed class SwitchingConnector(InMemoryCarrierConnector target) : ISshCarrierConnector
{
	private volatile InMemoryCarrierConnector _target = target;
	private int _attempts;
	private int _held;
	private int _mostHeld;

	public InMemoryCarrierConnector Target
	{
		set => _target = value;
	}

	public bool Refusing { get; set; }

	/// <summary>Gets or sets what every attempt waits for before it goes on.</summary>
	public Task? Gate { get; set; }

	public int Attempts => Volatile.Read(ref _attempts);

	/// <summary>Gets the most attempts that waited for the gate at once.</summary>
	public int MostHeld => Volatile.Read(ref _mostHeld);

	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _attempts);

		if (Gate is { IsCompleted: false } gate)
		{
			int held = Interlocked.Increment(ref _held);
			int most = Volatile.Read(ref _mostHeld);

			while (held > most && Interlocked.CompareExchange(ref _mostHeld, held, most) != most)
			{
				most = Volatile.Read(ref _mostHeld);
			}

			await gate.WaitAsync(cancellationToken);
			Interlocked.Decrement(ref _held);
		}

		return Refusing ? throw new SshCarrierException("The address refuses the connection.") : await _target.ConnectAsync(target, cancellationToken);
	}

	public async Task WaitForAttemptsAsync(int count, CancellationToken cancellationToken)
	{
		while (Attempts < count)
		{
			await Task.Delay(5, cancellationToken);
		}
	}
}
