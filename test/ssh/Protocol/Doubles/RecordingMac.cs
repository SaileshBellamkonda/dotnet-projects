// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A MAC as a consumer could plug it in: its tag is the one of <see cref="SequenceMac"/>, it records what it is given,
/// and it can be told to fail.
/// </summary>
internal sealed class RecordingMac(string name) : ISshMacAlgorithm
{
	/// <summary>Gets the keys it was made with.</summary>
	public ConcurrentQueue<string> Keys { get; } = new();

	/// <summary>Gets what each tag was computed over.</summary>
	public ConcurrentQueue<(uint SequenceNumber, string Packet)> Computed { get; } = new();

	/// <summary>Gets the sequence number of each packet that was checked.</summary>
	public ConcurrentQueue<uint> Verified { get; } = new();

	/// <summary>Gets a value indicating whether every check fails.</summary>
	public bool Refuses { get; init; }

	/// <summary>Gets what a check throws.</summary>
	public Exception? Failure { get; init; }

	/// <summary>Gets what making a tag throws.</summary>
	public Exception? ComputeFailure { get; init; }

	/// <summary>Gets the one message whose tag fails; <see langword="null"/> when every tag does.</summary>
	public byte? ComputeFailsOn { get; init; }

	public string Name => name;

	public int KeyLength => 20;

	public int TagLength => 32;

	public bool EncryptThenMac => false;

	public ISshMac Create(ReadOnlySpan<byte> key)
	{
		Keys.Enqueue(Convert.ToHexString(key));

		return new Instance(this);
	}

	private sealed class Instance(RecordingMac mac) : ISshMac
	{
		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
			// The message number follows the length and the padding length.
			if (mac.ComputeFailure is not null && (mac.ComputeFailsOn is null || mac.ComputeFailsOn == packet[5]))
			{
				throw mac.ComputeFailure;
			}

			mac.Computed.Enqueue((sequenceNumber, Convert.ToHexString(packet)));
			SequenceMac.Tag(sequenceNumber, packet).CopyTo(tag);
		}

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag)
		{
			mac.Verified.Enqueue(sequenceNumber);

			if (mac.Failure is not null)
			{
				throw mac.Failure;
			}

			return !mac.Refuses && SequenceMac.Tag(sequenceNumber, packet).AsSpan().SequenceEqual(tag);
		}

		public void Dispose()
		{
		}
	}
}
