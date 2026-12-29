// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>
/// An agent that answers from a script, so that a test of the client depends on no agent of the library. It serves one
/// connection after the other.
/// </summary>
internal sealed class FakeAgent(Func<AgentMessage, byte[]?> answer) : ISshAgentConnector
{
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets every request of the client.</summary>
	public ConcurrentQueue<AgentMessage> Received { get; } = new();

	/// <summary>Gets the number of connections the client has opened.</summary>
	public int Connections { get; private set; }

	/// <summary>Gets a task that completes when the client has closed a connection.</summary>
	public Task Closed => _closed.Task;

	/// <summary>Makes the answer to a list request.</summary>
	public static byte[] Identities(params byte[][] blobs)
	{
		PeerDataWriter contents = new PeerDataWriter().WriteUInt32((uint)blobs.Length);

		foreach (byte[] blob in blobs)
		{
			contents.WriteString(blob).WriteString(string.Empty);
		}

		return new AgentMessage(AgentNumbers.IDENTITIES_ANSWER, contents.ToArray()).Frame;
	}

	/// <summary>Makes the answer to a sign request.</summary>
	public static byte[] Signature(string algorithm) => new AgentMessage(
		AgentNumbers.SIGN_RESPONSE,
		new PeerDataWriter().WriteString(new PeerDataWriter().WriteString(algorithm).WriteString(new byte[64]).ToArray()).ToArray()).Frame;

	public static byte[] Failure() => new AgentMessage(AgentNumbers.FAILURE, []).Frame;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns its end and the script the other.")]
	public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		Connections++;
		_ = ServeAsync(server);

		return ValueTask.FromResult<ISshDuplex>(client);
	}

	private async Task ServeAsync(InMemoryCarrier carrier)
	{
		await using AgentWire wire = new(carrier);

		try
		{
			while (true)
			{
				AgentMessage request = await wire.ReceiveAsync(CancellationToken.None).ConfigureAwait(false);
				Received.Enqueue(request);
				byte[]? reply = answer(request);

				if (reply is not null)
				{
					await wire.SendBytesAsync(reply, CancellationToken.None).ConfigureAwait(false);
				}
			}
		}
		catch (IOException)
		{
			// The end of the stream and an abort both mean that the client is gone.
			_closed.TrySetResult();
		}
	}
}
