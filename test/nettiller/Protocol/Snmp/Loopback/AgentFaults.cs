// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// The faults a <see cref="LoopbackSnmpAgent"/> injects into the replies it is about to send. Each call arms a fault that the next reply uses up; armed faults combine on that reply. A dropped reply uses up only its drop.
/// </summary>
internal sealed class AgentFaults
{
	private readonly Lock _state = new();

	private int _drops;

	private Fault _next;

	/// <summary>Gets the datagram a garbled reply is replaced with: an ASCII word, which is no BER <c>SEQUENCE</c> and so no SNMP message.</summary>
	public static ReadOnlyMemory<byte> Garbage { get; } = "garbage"u8.ToArray();

	/// <summary>Loses the next replies.</summary>
	/// <param name="count">How many replies to lose.</param>
	public void DropNext(int count)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		lock (_state)
		{
			_drops += count;
		}
	}

	/// <summary>Sends the next reply twice.</summary>
	public void DuplicateNext() => Arm(static fault => fault with { Duplicate = true });

	/// <summary>Holds the next reply back until the one after it has been sent.</summary>
	public void SwapNext() => Arm(static fault => fault with { Swap = true });

	/// <summary>Sends the next reply after a delay on the agent's clock.</summary>
	/// <param name="delay">The delay.</param>
	public void DelayNext(TimeSpan delay)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
		Arm(fault => fault with { Delay = delay });
	}

	/// <summary>Cuts the next reply off.</summary>
	/// <param name="length">The number of bytes that are still sent.</param>
	public void TruncateNext(int length)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(length);
		Arm(fault => fault with { Length = length });
	}

	/// <summary>Sends the next reply from another source port than the one the request was sent to.</summary>
	public void FromAnotherPortNext() => Arm(static fault => fault with { OtherPort = true });

	/// <summary>Replaces the next reply with <see cref="Garbage"/>.</summary>
	public void GarbageNext() => Arm(static fault => fault with { Garble = true });

	/// <summary>Takes the fault of one reply.</summary>
	/// <returns>What to do with the reply.</returns>
	internal Fault Take()
	{
		lock (_state)
		{
			if (_drops > 0)
			{
				_drops--;
				return new Fault { Drop = true };
			}

			Fault fault = _next;
			_next = default;
			return fault;
		}
	}

	private void Arm(Func<Fault, Fault> change)
	{
		lock (_state)
		{
			_next = change(_next);
		}
	}

	/// <summary>What happens to one reply.</summary>
	internal readonly record struct Fault(bool Drop, bool Duplicate, bool Swap, TimeSpan Delay, int? Length, bool OtherPort, bool Garble);
}
