// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MailKit;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Stops one IMAP session when the server sends more than a step reads.</summary>
/// <param name="maxBytes">The most bytes the server may send.</param>
/// <remarks>
/// <para>
/// MailKit hands every block it receives to its protocol logger before it parses it, so the session ends here before the reply takes memory. This
/// logger only counts: it writes nothing and ignores what the client sends, which holds the sign-in.
/// </para>
/// <para>
/// The opening brackets are limited on their own. A reply can nest them, and MailKit keeps an object for every level, hundreds of times the size
/// of what was received.
/// </para>
/// </remarks>
internal sealed class ServerReadLimit(long maxBytes) : IProtocolLogger
{
	private const int MAX_OPENING_BRACKETS = 200_000;

	private long _bytes;
	private int _brackets;

	/// <summary>Gets whether the server sent more than the limits allow.</summary>
	public bool Exceeded { get; private set; }

	/// <inheritdoc/>
	public IAuthenticationSecretDetector? AuthenticationSecretDetector { get; set; }

	/// <inheritdoc/>
	public void LogConnect(Uri uri)
	{
	}

	/// <inheritdoc/>
	public void LogClient(byte[] buffer, int offset, int count)
	{
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidDataException">The server sent more than the limits allow.</exception>
	public void LogServer(byte[] buffer, int offset, int count)
	{
		_bytes += count;
		_brackets += buffer.AsSpan(offset, count).Count((byte)'(');
		if (_bytes > maxBytes || _brackets > MAX_OPENING_BRACKETS)
		{
			Exceeded = true;
			throw new InvalidDataException("The server sent more than the step reads.");
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
	}
}
