// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The <c>gssapi-with-mic</c> method of a client.
/// </summary>
/// <remarks>
/// <para>
/// One instance sends one request, which lists its mechanisms in preference order. To rank another method between two
/// mechanisms, give each its own instance.
/// </para>
/// <para>
/// The first step of each context is taken before the request: a mechanism that fails there, for example for lack of a
/// ticket, is not listed, and with none left the method throws without having sent anything. A context that fails later,
/// after the server's token, sends its error token, if it made one, and gives the request up
/// (<see cref="ISshClientAuthenticationContext.AbandonRequest"/>), so that the next method can run.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 3.1 to 3.9, 7.1 to 7.3.
/// </para>
/// </remarks>
public sealed class SshGssapiWithMicClientMethod : ISshClientAuthenticationMethod
{
	/// <summary>The name of the method.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string METHOD_NAME = "gssapi-with-mic";

	private readonly ISshGssMechanism[] _mechanisms;
	private readonly string? _serverName;
	private readonly bool _delegateCredentials;
	private readonly NetworkCredential? _credential;
	private readonly int _maximumTokenRounds;

	/// <summary>Initializes a new instance of the <see cref="SshGssapiWithMicClientMethod"/> class.</summary>
	/// <param name="mechanisms">The mechanisms, the preferred one first; at least one. SPNEGO is left out.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="mechanisms"/> is empty.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="mechanisms"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the settings allow no token.</exception>
	public SshGssapiWithMicClientMethod(IReadOnlyList<ISshGssMechanism> mechanisms, SshGssapiClientOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(mechanisms);

		if (mechanisms.Count == 0 || mechanisms.Any(static mechanism => mechanism is null))
		{
			throw new ArgumentException("At least one mechanism is needed, and none can be null.", nameof(mechanisms));
		}

		options ??= new SshGssapiClientOptions();
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaximumTokenRounds, 1, nameof(options));
		_mechanisms = [.. mechanisms.Where(static mechanism => !SshGssMessages.IsSpnego(mechanism.Oid.Span))];
		_serverName = options.ServerName;
		_delegateCredentials = options.DelegateCredentials;
		_credential = options.Credential;
		_maximumTokenRounds = options.MaximumTokenRounds;
		Messages =
		[
			new(SshGssMessages.RESPONSE, SentByServer: true, MaximumCount: 1),
			new(SshGssMessages.TOKEN, SentByServer: true, _maximumTokenRounds + 1),
			new(SshGssMessages.TOKEN, SentByServer: false, _maximumTokenRounds),
			new(SshGssMessages.EXCHANGE_COMPLETE, SentByServer: false, MaximumCount: 1),
			new(SshGssMessages.ERROR, SentByServer: true, MaximumCount: 1),
			new(SshGssMessages.ERROR_TOKEN, SentByServer: true, MaximumCount: 1),
			new(SshGssMessages.ERROR_TOKEN, SentByServer: false, MaximumCount: 1),
			new(SshGssMessages.INTEGRITY_CODE, SentByServer: false, MaximumCount: 1),
		];
	}

	/// <inheritdoc/>
	public string Name => METHOD_NAME;

	/// <inheritdoc/>
	/// <remarks>The server has to be known first, above all when a credential is delegated to it.</remarks>
	public SshTransportProtections RequiredProtection => SshTransportProtections.ServerAuthentication;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; }

	/// <inheritdoc/>
	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		// RFC 4462 section 7.1: an address names no service, and no name is looked up for it.
		if (_serverName is null && IPAddress.TryParse(context.HostName, out _))
		{
			return;
		}

		List<Attempt> attempts = [];

		try
		{
			SshException? failure = Begin("host@" + (_serverName ?? context.HostName), attempts);

			if (attempts.Count == 0)
			{
				if (failure is not null)
				{
					throw failure;
				}

				return;
			}

			await context.SendRequestAsync(Request(attempts), cancellationToken).ConfigureAwait(false);
			SshAuthenticationReply reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

			if (reply.Status == SshAuthenticationStatus.MethodMessage)
			{
				await ExchangeAsync(context, Chosen(attempts, reply.Message), cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			// Gap AUT-G9.
			foreach (Attempt attempt in attempts)
			{
				attempt.Context.Dispose();
			}
		}
	}

	private static byte[] Request(List<Attempt> attempts)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteUInt32((uint)attempts.Count);

		foreach (Attempt attempt in attempts)
		{
			writer.WriteString(attempt.Oid.Span);
		}

		return output.WrittenSpan.ToArray();
	}

	private static Attempt Chosen(List<Attempt> attempts, SshMessage response)
	{
		if (response.Number != SshGssMessages.RESPONSE)
		{
			throw SshGssMessages.Violation("The server did not choose a mechanism first.");
		}

		byte[] oid = SshGssMessages.ReadField(response.Body);

		return attempts.Find(attempt => attempt.Oid.Span.SequenceEqual(oid))
			?? throw SshGssMessages.Violation("The server chose a mechanism that was not offered.");
	}

	/// <summary>Waits for the server's next token; <see langword="null"/> once the server answered the request.</summary>
	private static async ValueTask<SshMessage?> ReadTokenAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken)
	{
		while (true)
		{
			SshAuthenticationReply reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

			if (reply.Status != SshAuthenticationStatus.MethodMessage)
			{
				return null;
			}

			switch (reply.Message.Number)
			{
				case SshGssMessages.TOKEN:
					return reply.Message;
				case SshGssMessages.ERROR:
					break;
				case SshGssMessages.ERROR_TOKEN:
					// The server gave up; its failure follows.
					await ReadAnswerAsync(context, cancellationToken).ConfigureAwait(false);

					return null;
				default:
					throw SshGssMessages.Violation($"Message {reply.Message.Number} is out of order.");
			}
		}
	}

	private static async ValueTask ReadAnswerAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken)
	{
		SshAuthenticationReply reply;

		do
		{
			reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		}
		while (reply.Status == SshAuthenticationStatus.MethodMessage);
	}

	// RFC 4462 sections 3.4 and 3.9: the server answers nothing more, and a new request replaces this one.
	private static SshException GiveUp(ISshClientAuthenticationContext context, string message)
	{
		context.AbandonRequest();

		return new SshException(message);
	}

	/// <summary>Creates the contexts and takes their first step.</summary>
	/// <returns>The last failure, when a mechanism failed.</returns>
	private SshException? Begin(string targetName, List<Attempt> attempts)
	{
		SshException? failure = null;

		foreach (ISshGssMechanism mechanism in _mechanisms)
		{
			ISshGssContext? gss = null;

			try
			{
				gss = mechanism.CreateClientContext(new SshGssClientContextOptions
				{
					TargetName = targetName,
					DelegateCredentials = _delegateCredentials,
					RequireMutualAuthentication = false,
					Credential = _credential,
				});
				SshGssStep first = gss.ProcessToken([]);

				if (first.Error is SshGssError error)
				{
					failure = new SshException(error.Message);
				}
				else
				{
					attempts.Add(new Attempt(gss, mechanism.Oid, first));
					gss = null;
				}
			}
			catch (SshException exception)
			{
				failure = exception;
			}
			finally
			{
				gss?.Dispose();
			}
		}

		return failure;
	}

	private async ValueTask ExchangeAsync(ISshClientAuthenticationContext context, Attempt attempt, CancellationToken cancellationToken)
	{
		ISshGssContext gss = attempt.Context;
		SshGssStep step = attempt.First;
		int sent = 0;

		while (true)
		{
			if (!step.OutputToken.IsEmpty)
			{
				if (++sent > _maximumTokenRounds)
				{
					throw GiveUp(context, "The GSS context takes more tokens than this client sends.");
				}

				await context.SendAsync(new SshMessage(SshGssMessages.TOKEN, SshGssMessages.Field(step.OutputToken.Span)), cancellationToken)
					.ConfigureAwait(false);
			}

			if (gss.IsCompleted)
			{
				break;
			}

			if (await ReadTokenAsync(context, cancellationToken).ConfigureAwait(false) is not SshMessage token)
			{
				return;
			}

			step = gss.ProcessToken(SshGssMessages.ReadField(token.Body));

			if (step.Error is SshGssError error)
			{
				if (!step.OutputToken.IsEmpty)
				{
					await context.SendAsync(new SshMessage(SshGssMessages.ERROR_TOKEN, SshGssMessages.Field(step.OutputToken.Span)), cancellationToken)
						.ConfigureAwait(false);
				}

				throw GiveUp(context, error.Message);
			}
		}

		SshMessage last = gss.HasIntegrity
			? new SshMessage(SshGssMessages.INTEGRITY_CODE, SshGssMessages.Field(gss.ComputeIntegrityCode(SshGssMessages.Covered(context, METHOD_NAME))))
			: new SshMessage(SshGssMessages.EXCHANGE_COMPLETE, default);
		await context.SendAsync(last, cancellationToken).ConfigureAwait(false);
		await ReadAnswerAsync(context, cancellationToken).ConfigureAwait(false);
	}

	private sealed record Attempt(ISshGssContext Context, ReadOnlyMemory<byte> Oid, SshGssStep First);
}
