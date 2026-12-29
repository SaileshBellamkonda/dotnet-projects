// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Ssh.Testing.Contracts.SshContractViolationException;

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>The scenarios every <see cref="ISshKeyExchangeAlgorithm"/> passes.</summary>
/// <remarks>
/// <para>
/// Both sides run in memory, with a made-up host key and signature. A method that proves the server itself needs
/// whatever credentials it takes from its host, and fails these scenarios without them.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7 and 8.
/// </para>
/// </remarks>
public static class SshKeyExchangeContractScenarios
{
	/// <summary>Gets the scenarios.</summary>
	/// <value>The declaration, the agreement of both sides, fresh secrets, changed messages and cancellation.</value>
	public static IReadOnlyList<SshContractScenario<ISshKeyExchangeAlgorithm>> All { get; } =
	[
		new("Declaration_IsConsistent", "A method declares a name, a hash, its messages with numbers from 30 to 49, and what it needs of the host key.", Declaration),
		new("BothSides_Agree", "Both sides return the same secret and the same exchange hash, send only declared messages, and the client returns what the server signed.", Agreement),
		new("Runs_DoNotRepeat", "Two runs of one instance give different secrets.", Fresh),
		new("ChangedMessage_DoesNotPass", "A message changed on the way makes a side fail, the exchange hashes differ or the signature wrong.", Changes),
		new("Cancellation_EndsARun", "A run that waits for its peer ends when it is cancelled.", Cancellation),
	];

	private static Task Declaration(ISshKeyExchangeAlgorithm method, CancellationToken cancellationToken)
	{
		Require(SshCipherContractScenarios.IsName(method.Name), "The name is not 1 to 64 printable US-ASCII characters without space or comma.");
		Require(method.Hash is { HashLength: > 0 }, "The method has no hash.");
		Require(method.SecurityStrength >= 0, "The security strength is negative.");
		Require(method.Messages.All(static message => message.Number is >= 30 and <= 49 && message.MaximumCount > 0), "A declared message is not of 30 to 49, or has no count.");
		Require(
			method.Messages.DistinctBy(static message => (message.Number, message.SentByServer)).Count() == method.Messages.Count,
			"A message is declared twice.");
		Require(
			method.ServerProof != SshServerProof.HostSignature || method.RequiredHostKeyCapabilities != default,
			"A method proved by a host signature needs a host key that signs.");

		return Task.CompletedTask;
	}

	private static async Task Agreement(ISshKeyExchangeAlgorithm method, CancellationToken cancellationToken)
	{
		SshKeyExchangeContractRun run = await SshKeyExchangeContractRun.StartAsync(method, change: null, cancellationToken).ConfigureAwait(false);
		(SshKeyExchangeResult client, SshKeyExchangeResult server) = Completed(run);

		Require(client.ExchangeHash.Length == method.Hash.HashLength, "The exchange hash is not as long as a digest.");
		Require(client.ExchangeHash.Span.SequenceEqual(server.ExchangeHash.Span), "The sides have different exchange hashes.");
		Require(client.SharedSecret.Length > 0, "There is no shared secret.");
		Require(client.SharedSecret.Span.SequenceEqual(server.SharedSecret.Span), "The sides have different shared secrets.");

		if (method.ServerProof == SshServerProof.HostSignature)
		{
			Require(run.SignedHash is not null && server.ExchangeHash.Span.SequenceEqual(run.SignedHash), "The server did not have its exchange hash signed.");
			Require(client.HostKeyBlob.Span.SequenceEqual(run.HostKey), "The client does not return the host key of the server.");
			Require(client.HostKeySignature.Span.SequenceEqual(run.Signature), "The client does not return the signature of the server.");
		}
	}

	private static async Task Fresh(ISshKeyExchangeAlgorithm method, CancellationToken cancellationToken)
	{
		SshKeyExchangeContractRun first = await SshKeyExchangeContractRun.StartAsync(method, change: null, cancellationToken).ConfigureAwait(false);
		SshKeyExchangeContractRun second = await SshKeyExchangeContractRun.StartAsync(method, change: null, cancellationToken).ConfigureAwait(false);

		Require(!Completed(first).Client.SharedSecret.Span.SequenceEqual(Completed(second).Client.SharedSecret.Span), "Two runs give the same secret.");
	}

	private static async Task Changes(ISshKeyExchangeAlgorithm method, CancellationToken cancellationToken)
	{
		SshKeyExchangeContractRun clean = await SshKeyExchangeContractRun.StartAsync(method, change: null, cancellationToken).ConfigureAwait(false);
		_ = Completed(clean);

		for (int message = 0; message < clean.Messages; message++)
		{
			// The last byte and one in the middle: a signature or key at the end, and what comes before it.
			foreach (bool last in (bool[])[true, false])
			{
				int changed = message;
				SshKeyExchangeContractRun run = await SshKeyExchangeContractRun.StartAsync(
					method,
					(index, body) =>
					{
						byte[] copy = body.ToArray();

						if (index == changed && copy.Length > 0)
						{
							copy[last ? copy.Length - 1 : copy.Length / 2] ^= 1;
						}

						return copy;
					},
					cancellationToken).ConfigureAwait(false);

				Require(!Passed(run), $"A changed {(last ? "last" : "middle")} byte of message {message + 1} goes unnoticed.");
			}
		}
	}

	private static async Task Cancellation(ISshKeyExchangeAlgorithm method, CancellationToken cancellationToken)
	{
		foreach (bool server in (bool[])[false, true])
		{
			using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			Task run = SshKeyExchangeContractRun.RunAloneAsync(method, server, cancel.Token);
			cancel.CancelAfter(TimeSpan.FromMilliseconds(200));
			Task first = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken)).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			Require(first == run, $"A cancelled run of the {(server ? "server" : "client")} does not end.");

			// How it ended does not matter: a side that needs nothing of its peer to finish may have finished.
			await run.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	private static (SshKeyExchangeResult Client, SshKeyExchangeResult Server) Completed(SshKeyExchangeContractRun run)
	{
		Require(run.Violations.Count == 0, string.Join(' ', run.Violations));

		return run is { Client.Result: { } client, Server.Result: { } server }
			? (client, server)
			: throw new SshContractViolationException(
				$"A side failed: {run.Client.Failure?.Message ?? run.Server.Failure?.Message}",
				run.Client.Failure ?? run.Server.Failure!);
	}

	// Whether both sides ended as if nothing had happened, so that the libraries would accept the exchange.
	private static bool Passed(SshKeyExchangeContractRun run)
	{
		if (run is not { Client.Result: { } client, Server.Result: { } server }
			|| !client.ExchangeHash.Span.SequenceEqual(server.ExchangeHash.Span))
		{
			return false;
		}

		// A signature that differs from the one made is refused by the libraries, which check it against the hash.
		return run.Algorithm.ServerProof != SshServerProof.HostSignature
			|| !client.HostKeyBlob.Span.SequenceEqual(run.HostKey)
			|| client.HostKeySignature.Span.SequenceEqual(run.Signature);
	}
}
