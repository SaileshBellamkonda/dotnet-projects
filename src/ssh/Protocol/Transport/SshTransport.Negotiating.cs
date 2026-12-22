// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Protocol.Transport;

// What the first KEXINIT messages settle: the guessed packet and strict key exchange.
// Specification: RFC 4253 sections 7 and 7.1; draft-ietf-sshm-strict-kex-03 section 3.
public sealed partial class SshTransport
{
	// Fixed by the first exchange for the whole connection.
	private bool _strict;
	private bool _strictFirstExchange;
	private bool _discardGuessed;
	private Guess? _guess;

	private bool OffersStrictKeyExchange => _options.StrictKeyExchange;

	/// <summary>Turns strict key exchange on when both first messages offer it.</summary>
	private void AgreeStrictness(SshKeyExchangeInit client, SshKeyExchangeInit server, uint peerSequenceNumber)
	{
		_strict = SshStrictKeyExchange.IsAgreed(client, server);

		if (_strict && peerSequenceNumber != 0)
		{
			throw Violation("Under strict key exchange the key exchange init is the first packet.");
		}

		_strictFirstExchange = _strict;
	}

	/// <summary>
	/// Sends the first KEXINIT with a guessed packet: the first message of the preferred method, when that method has
	/// the client send first.
	/// </summary>
	private async ValueTask SendGuessAsync()
	{
		SshKeyExchangeInit offer = Offer();

		if (_options.Registry.KeyExchanges.Count == 0 || offer.ServerHostKeyAlgorithms.Count == 0)
		{
			// Nothing to guess with; the negotiation reports what is missing.
			await SendKexInitAsync(offer).ConfigureAwait(false);

			return;
		}

		ISshKeyExchangeAlgorithm method = Find(_options.Registry.KeyExchanges, offer.KeyExchangeAlgorithms[0]);
		SshExchangeContext context = CreateContext(method, offer.ServerHostKeyAlgorithms[0]);
		context.BeginGuess();

		Task<SshKeyExchangeResult> run = RunMethodAsync(method, context).AsTask();
		_guess = new Guess(context, method, run);
		await Task.WhenAny(run, context.Waiting).WaitAsync(_lifetime.Token).ConfigureAwait(false);

		byte[]? guessed = context.Held.Count > 0 ? context.Held[0] : null;
		await SendKexInitAsync(offer with { FirstKexPacketFollows = guessed is not null }, guessed).ConfigureAwait(false);
	}

	/// <summary>Runs the negotiated method, or finishes the guessed run when it guessed that method.</summary>
	private async ValueTask<SshKeyExchangeResult> RunAgreedMethodAsync(
		ISshKeyExchangeAlgorithm method,
		SshExchangeContext context,
		bool guessRight)
	{
		if (_guess is not Guess guess)
		{
			return await RunMethodAsync(method, context).ConfigureAwait(false);
		}

		_guess = null;

		if (guess.Method != method || guess.Context.HostKeyAlgorithm != context.HostKeyAlgorithm)
		{
			await DiscardAsync(guess).ConfigureAwait(false);

			return await RunMethodAsync(method, context).ConfigureAwait(false);
		}

		guess.Context.ClientInit = context.ClientInit;
		guess.Context.ServerInit = context.ServerInit;

		// The peer drops a guess that is not right, so the first message goes again, and then any the run sent after it.
		foreach (byte[] payload in guess.Context.Held.Skip(guessRight ? 1 : 0))
		{
			await SendExchangeAsync(payload).ConfigureAwait(false);
		}

		guess.Context.AcceptGuess();

		return await guess.Run.ConfigureAwait(false);
	}

	/// <summary>Stops a run that guessed wrong and clears what it may have produced.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The abandoned run may fail in any way, and nothing of it is used.")]
	private async ValueTask DiscardAsync(Guess guess)
	{
		guess.Context.AbandonGuess();

		try
		{
			SshKeyExchangeResult result = await guess.Run.WaitAsync(_lifetime.Token).ConfigureAwait(false);
			CryptographicOperations.ZeroMemory(result.SharedSecret.Span);
			result.KeyExchangeState?.Dispose();
		}
		catch (Exception) when (!_lifetime.IsCancellationRequested)
		{
			// Being abandoned is how the run ends.
		}
	}

	private sealed record Guess(SshExchangeContext Context, ISshKeyExchangeAlgorithm Method, Task<SshKeyExchangeResult> Run);
}
