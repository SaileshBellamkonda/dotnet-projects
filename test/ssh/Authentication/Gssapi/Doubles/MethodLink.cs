// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>What one request did on both sides.</summary>
internal sealed record Linked(SshServerAuthenticationResult Result, IReadOnlyList<SshMessage> FromClient, IReadOnlyList<SshMessage> FromServer);

/// <summary>Runs a client's method against a server's method, without a connection.</summary>
internal static class MethodLink
{
	public static async Task<Linked> RunAsync(
		ISshClientAuthenticationMethod clientMethod,
		ISshServerAuthenticationMethod serverMethod,
		CancellationToken cancellationToken,
		string user = "alice",
		IDisposable? clientState = null,
		IDisposable? serverState = null)
	{
		ClientContext client = new(clientMethod.Messages) { UserName = user, KeyExchangeState = clientState };
		Task clientRun = clientMethod.AuthenticateAsync(client, cancellationToken).AsTask();
		SshMessage request = await client.NextAsync(clientRun, cancellationToken);
		Assert.Equal(GssNumbers.REQUEST, request.Number);
		ServerContext server = new(serverMethod.Messages) { UserName = user, KeyExchangeState = serverState, RequestFields = request.Body };
		Task<SshServerAuthenticationResult> serverRun = serverMethod.AuthenticateAsync(server, cancellationToken).AsTask();
		using CancellationTokenSource done = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task toServer = PumpAsync(client, message => server.Push(message.Number, new PeerDataWriter().WriteRaw(message.Body.Span)), done.Token);
		Task toClient = PumpAsync(server, message => client.Reply(message.Number, new PeerDataWriter().WriteRaw(message.Body.Span)), done.Token);

		try
		{
			// A client that fails ends the test at once; the server would wait for a message that never comes.
			if (await Task.WhenAny(serverRun, clientRun) == clientRun)
			{
				await clientRun;
			}

			SshServerAuthenticationResult result = await serverRun;
			server.Complete();
			await toClient;
			client.Finish(result.Decision == SshServerAuthenticationDecision.Accepted ? SshAuthenticationStatus.Success : SshAuthenticationStatus.Failure);
			await clientRun;

			return new Linked(result, [.. client.Sent], [.. server.Sent]);
		}
		finally
		{
			await done.CancelAsync();
			await Task.WhenAll(toServer, toClient).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	private static async Task PumpAsync(MethodContext from, Action<SshMessage> to, CancellationToken cancellationToken)
	{
		await foreach (SshMessage message in from.Pending.ReadAllAsync(cancellationToken).ConfigureAwait(false))
		{
			to(message);
		}
	}
}
