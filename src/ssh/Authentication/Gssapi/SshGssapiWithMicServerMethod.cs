// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The <c>gssapi-with-mic</c> method of a server.
/// </summary>
/// <remarks>
/// <para>
/// It takes the first mechanism of the request that it has, and lets the principal of the established context in as the
/// user that <see cref="ISshGssPrincipalMapper"/> returns. A client's error token ends the request without a failure
/// message.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 3.1 to 3.9.
/// </para>
/// </remarks>
public sealed class SshGssapiWithMicServerMethod : ISshServerAuthenticationMethod
{
	private readonly ISshGssMechanism[] _mechanisms;
	private readonly ISshGssPrincipalMapper _mapper;
	private readonly bool _requireIntegrity;
	private readonly int _maximumTokenRounds;

	/// <summary>Initializes a new instance of the <see cref="SshGssapiWithMicServerMethod"/> class.</summary>
	/// <param name="mechanisms">The mechanisms the server supports; at least one. SPNEGO is never taken.</param>
	/// <param name="mapper">The policy that says which user a principal may log in as.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="mechanisms"/> is empty.</exception>
	/// <exception cref="ArgumentNullException">Thrown when an argument other than the settings is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the settings allow no token.</exception>
	// Gap AUT-G18.
	public SshGssapiWithMicServerMethod(
		IReadOnlyList<ISshGssMechanism> mechanisms,
		ISshGssPrincipalMapper mapper,
		SshGssapiServerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(mechanisms);
		ArgumentNullException.ThrowIfNull(mapper);

		if (mechanisms.Count == 0 || mechanisms.Any(static mechanism => mechanism is null))
		{
			throw new ArgumentException("At least one mechanism is needed, and none can be null.", nameof(mechanisms));
		}

		options ??= new SshGssapiServerOptions();
		// Gap AUT-G19.
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaximumTokenRounds, 1, nameof(options));
		_mechanisms = [.. mechanisms.Where(static mechanism => !SshGssMessages.IsSpnego(mechanism.Oid.Span))];
		_mapper = mapper;
		_requireIntegrity = options.RequireIntegrity;
		_maximumTokenRounds = options.MaximumTokenRounds;
		Messages =
		[
			new(SshGssMessages.RESPONSE, SentByServer: true, MaximumCount: 1),
			// One more than the limit, so that the token past it gets a failure and not a disconnect.
			new(SshGssMessages.TOKEN, SentByServer: false, _maximumTokenRounds + 1),
			new(SshGssMessages.TOKEN, SentByServer: true, _maximumTokenRounds),
			new(SshGssMessages.EXCHANGE_COMPLETE, SentByServer: false, MaximumCount: 1),
			new(SshGssMessages.ERROR, SentByServer: true, MaximumCount: 1),
			new(SshGssMessages.ERROR_TOKEN, SentByServer: true, MaximumCount: 1),
			new(SshGssMessages.ERROR_TOKEN, SentByServer: false, MaximumCount: 1),
			new(SshGssMessages.INTEGRITY_CODE, SentByServer: false, MaximumCount: 1),
		];
	}

	/// <inheritdoc/>
	public string Name => SshGssapiWithMicClientMethod.METHOD_NAME;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection => SshTransportProtections.Integrity;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; }

	/// <inheritdoc/>
	public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(ISshServerAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (Select(context.RequestFields.Span) is not ISshGssMechanism mechanism)
		{
			return new SshServerAuthenticationResult();
		}

		using ISshGssContext gss = mechanism.CreateServerContext();
		await context.SendAsync(new SshMessage(SshGssMessages.RESPONSE, SshGssMessages.Field(mechanism.Oid.Span)), cancellationToken)
			.ConfigureAwait(false);
		int tokens = 0;

		while (true)
		{
			SshMessage message = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

			switch (message.Number)
			{
				case SshGssMessages.TOKEN when !gss.IsCompleted && ++tokens <= _maximumTokenRounds:
					SshGssStep step = gss.ProcessToken(SshGssMessages.ReadField(message.Body));

					if (step.Error is SshGssError error)
					{
						await context.SendAsync(new SshMessage(SshGssMessages.ERROR, SshGssMessages.Error(error)), cancellationToken)
							.ConfigureAwait(false);
						await SendTokenAsync(context, SshGssMessages.ERROR_TOKEN, step.OutputToken, cancellationToken).ConfigureAwait(false);

						return new SshServerAuthenticationResult();
					}

					await SendTokenAsync(context, SshGssMessages.TOKEN, step.OutputToken, cancellationToken).ConfigureAwait(false);

					break;
				case SshGssMessages.INTEGRITY_CODE:
					byte[] code = SshGssMessages.ReadField(message.Body);

					return gss.IsCompleted && gss.HasIntegrity
						// Gap AUT-G21.
						&& gss.VerifyIntegrityCode(SshGssMessages.Covered(context, SshGssapiWithMicClientMethod.METHOD_NAME), code)
							? await SshGssMessages.AcceptAsync(_mapper, gss, context.UserName, cancellationToken).ConfigureAwait(false)
							: new SshServerAuthenticationResult();
				case SshGssMessages.EXCHANGE_COMPLETE:
					return gss.IsCompleted && !gss.HasIntegrity && !_requireIntegrity
						? await SshGssMessages.AcceptAsync(_mapper, gss, context.UserName, cancellationToken).ConfigureAwait(false)
						: new SshServerAuthenticationResult();
				case SshGssMessages.ERROR_TOKEN:
					// The context learns why the client gives up, and no failure message may answer this.
					if (!gss.IsCompleted)
					{
						gss.ProcessToken(SshGssMessages.ReadField(message.Body));
					}

					return new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Answered };
				default:
					return new SshServerAuthenticationResult();
			}
		}
	}

	private static async ValueTask SendTokenAsync(
		ISshServerAuthenticationContext context,
		byte number,
		ReadOnlyMemory<byte> token,
		CancellationToken cancellationToken)
	{
		if (!token.IsEmpty)
		{
			await context.SendAsync(new SshMessage(number, SshGssMessages.Field(token.Span)), cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Takes the first mechanism of the request that the server has.</summary>
	private ISshGssMechanism? Select(ReadOnlySpan<byte> requestFields)
	{
		SshDataReader reader = new(requestFields);
		uint count = reader.ReadUInt32();

		// Every mechanism takes at least the four bytes of its length.
		if (count > (uint)reader.Remaining / sizeof(uint))
		{
			throw SshGssMessages.Violation("The request names more mechanisms than it holds.");
		}

		ISshGssMechanism? selected = null;

		for (uint i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> oid = reader.ReadString();

			for (int candidate = 0; selected is null && candidate < _mechanisms.Length; candidate++)
			{
				if (_mechanisms[candidate].Oid.Span.SequenceEqual(oid))
				{
					selected = _mechanisms[candidate];
				}
			}
		}

		return reader.Remaining == 0 ? selected : throw SshGssMessages.Violation("The request has bytes after its mechanisms.");
	}
}
