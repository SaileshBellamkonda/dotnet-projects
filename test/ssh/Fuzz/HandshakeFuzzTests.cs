// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.TestKit;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The first key exchange (RFC 4253 sections 7 and 8, RFC 8731), where nobody is authenticated yet: what one end said
/// in a real handshake is mutated and played to a new transport of the other end.
/// </summary>
/// <remarks>
/// The new transport has a new ephemeral key, so it refuses even an unchanged recording, at the latest at the first
/// encrypted packet. That is after it has read the identification, the key exchange init, the exchange messages, the host
/// key and the signature.
/// </remarks>
public sealed class HandshakeFuzzTests
{
	// What comes after this is encrypted or close to it, and a mutation of it says nothing.
	private const int RECORDED = 4096;

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RecordedHandshake(bool toServer)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await using PeerSshServer peer = new();
		(InMemoryCarrier clientEnd, InMemoryCarrier serverEnd) = InMemoryCarrier.CreatePair();
		await using TappedCarrier heard = new(toServer ? serverEnd : clientEnd);
		await peer.ConnectAsync(toServer ? clientEnd : heard, toServer ? heard : serverEnd, token);
		byte[] recorded = [.. heard.CopySeen().Take(RECORDED)];

		await using PeerSshServer other = new();

		// The unchanged recording is refused too, so the check of the fuzzer on its seed cannot tell how far it got. The
		// refusal has to be the one of the last check, or every mutation of it would stop before the interesting code.
		SshDisconnectedException refusal = await Assert.ThrowsAsync<SshDisconnectedException>(() => PlayAsync(recorded, token));
		Assert.Equal(toServer ? SshDisconnectReason.MacError : SshDisconnectReason.KeyExchangeFailed, refusal.Disconnect?.Reason);

		await Fuzzer.RunAsync(
			[recorded],
			async (input, caseToken) =>
			{
				try
				{
					await PlayAsync(input, caseToken);
				}
				catch (SshException)
				{
					// The refusal every one of these ends in.
				}
			},
			3_000);

		async Task PlayAsync(byte[] input, CancellationToken cancellationToken)
		{
			Duplex carrier = new(input);

			if (toServer)
			{
				await other.AcceptAsync(carrier, cancellationToken);
			}
			else
			{
				await using SshTransport transport = await SshTransport.ConnectAsync(carrier, other.ClientOptions(), cancellationToken);
				await transport.RequestServiceAsync("ssh-userauth", cancellationToken);
			}
		}
	}
}
