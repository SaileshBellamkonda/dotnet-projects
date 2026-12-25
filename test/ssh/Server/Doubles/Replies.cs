// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>Checks on what the server answers during and right after authentication.</summary>
internal static class Replies
{
	/// <summary>Number 60 means what the method of the running request says (RFC 4252, RFC 4256).</summary>
	public const byte PUBLIC_KEY_OK = 60;

	public const byte PASSWORD_CHANGE_REQUEST = 60;
	public const byte INFORMATION_REQUEST = 60;
	public const byte INFORMATION_RESPONSE = 61;

	public static void Success(SshMessage message) => Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, message.Number);

	/// <summary>Checks for USERAUTH_FAILURE and returns it.</summary>
	public static SshAuthenticationFailure Failure(SshMessage message, bool partialSuccess = false)
	{
		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, message.Number);
		SshAuthenticationFailure failure = SshAuthenticationMessages.ParseFailure(message);
		Assert.Equal(partialSuccess, failure.PartialSuccess);

		return failure;
	}

	/// <summary>
	/// Sends a global request with a reply wanted and checks that its refusal is the next message: nothing else was on
	/// the way, so no second success and no further authentication answer.
	/// </summary>
	public static async Task NothingPendingAsync(ClientPeer peer, CancellationToken cancellationToken)
	{
		byte[] body = new PeerDataWriter().WriteString("probe@tests.invalid").WriteBoolean(true).ToArray();
		await peer.Transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, body), cancellationToken);

		Assert.Equal(SshMessageNumbers.REQUEST_FAILURE, (await peer.ReceiveAsync(cancellationToken)).Number);
	}

	/// <summary>Reads until the server disconnects and returns the exception that says why.</summary>
	public static Task<SshDisconnectedException> DisconnectedAsync(ClientPeer peer, CancellationToken cancellationToken) =>
		Assert.ThrowsAsync<SshDisconnectedException>(async () =>
		{
			while (true)
			{
				await peer.ReceiveAsync(cancellationToken);
			}
		});

	/// <summary>
	/// Makes requests until the server disconnects, and returns how many were answered with
	/// <paramref name="expected"/>. The disconnect has to be that of a limit on attempts.
	/// </summary>
	public static async Task<int> UntilDisconnectedAsync(int requests, Func<int, Task<SshMessage>> request, byte expected)
	{
		int answered = 0;

		try
		{
			for (int i = 0; i < requests; i++)
			{
				Assert.Equal(expected, (await request(i)).Number);
				answered++;
			}
		}
		catch (SshDisconnectedException ended)
		{
			Assert.Equal(SshDisconnectReason.NoMoreAuthMethodsAvailable, ended.Disconnect?.Reason);

			return answered;
		}

		Assert.Fail("The server did not disconnect.");

		return answered;
	}
}
