// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exceptions;

/// <summary>
/// The failure type raised by every containerlab-driving operation in <c>ContainerLab</c>.
/// </summary>
/// <remarks>
/// <para>
/// Mirrors NetTiller's own <c>[NT:&lt;Code&gt;]</c> failure-reason convention (<c>GoldBull.NetTiller.Workflow.NetTillerFailure</c>) with a <c>[CLAB:&lt;Code&gt;]</c>
/// prefix: a stable, ASCII-letter code from <see cref="ContainerLabErrorCodes"/>, embedded at the start of <see cref="Exception.Message"/> so the code survives
/// logging and any boundary that preserves only message text, plus a convenience <see cref="Code"/> property for a caller that already holds the exception
/// instance. <see cref="IsNonRetriable"/> classifies the code through <see cref="ContainerLabErrorCodes.IsNonRetriableCode(string?)"/>, so every throw site shares
/// one classification instead of deciding retriability ad hoc at each call.
/// </para>
/// <para>
/// The message passed to <see cref="Create(string, string?)"/>/<see cref="Create(string, string?, Exception)"/> is bounded to a fixed maximum length and has its
/// control characters neutralized before it is embedded, so a message built from external text (containerlab's own stderr, a topology field) cannot inject a
/// line break or escape sequence into a log. Any literal
/// <c>[CLAB:</c> the external text happened to contain is rewritten to <c>[CLAB.</c> first, so it cannot be mistaken for the real code prefix this type adds.
/// </para>
/// <para>
/// The parameterless, message-only, and message-and-inner-exception constructors exist only to satisfy the standard exception-constructor convention (CA1032).
/// Code in this library always throws through <see cref="Create(string, string?)"/>/<see cref="Create(string, string?, Exception)"/> instead of a code-carrying
/// constructor overload: a constructor overload shaped <c>(string code, string? message)</c> alongside the CA1032-mandated
/// <c>(string message, Exception innerException)</c> would make <c>new ContainerLabException(code, null)</c> ambiguous — a <see langword="null"/> second
/// argument converts equally well to <see langword="string"/> and to <see cref="Exception"/>, and nothing breaks the tie. Static factory methods have no such
/// ambiguity with constructor overloads, which is also why NetTiller's own mirrored convention (<c>NetTillerFailure.Create</c>) is a static factory and not a
/// constructor overload on the exception type it wraps.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabErrorCodes"/>
public sealed class ContainerLabException : Exception
{
	private const string REASON_PREFIX = "[CLAB:";
	private const string FORGED_PREFIX_REPLACEMENT = "[CLAB.";
	private const int MAX_MESSAGE_LENGTH = 2000;

	/// <summary>Initializes a new instance of the <see cref="ContainerLabException"/> class.</summary>
	public ContainerLabException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContainerLabException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public ContainerLabException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ContainerLabException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public ContainerLabException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the failure code embedded in <see cref="Exception.Message"/>, or <see langword="null"/> when this instance was created through one of the standard constructors instead of <see cref="Create(string, string?)"/>/<see cref="Create(string, string?, Exception)"/>.</summary>
	/// <value>One of <see cref="ContainerLabErrorCodes"/>, an unrecognized code a future version introduced, or <see langword="null"/>.</value>
	public string? Code { get; private init; }

	/// <summary>
	/// Creates a <see cref="ContainerLabException"/> with a classifiable failure code.
	/// </summary>
	/// <param name="code">The failure code, normally one of <see cref="ContainerLabErrorCodes"/>. Must contain only ASCII letters.</param>
	/// <param name="message">The human-readable detail, or <see langword="null"/> for a reason that is only the code. Bounded and scrubbed before it reaches <see cref="Exception.Message"/>.</param>
	/// <returns>The exception, ready to throw.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, whitespace, or contains a character other than an ASCII letter.</exception>
	public static ContainerLabException Create(string code, string? message) => new(FormatReason(code, message)) { Code = code };

	/// <summary>
	/// Creates a <see cref="ContainerLabException"/> with a classifiable failure code and an inner exception.
	/// </summary>
	/// <param name="code">The failure code, normally one of <see cref="ContainerLabErrorCodes"/>. Must contain only ASCII letters.</param>
	/// <param name="message">The human-readable detail, or <see langword="null"/> for a reason that is only the code. Bounded and scrubbed before it reaches <see cref="Exception.Message"/>.</param>
	/// <param name="innerException">The underlying exception.</param>
	/// <returns>The exception, ready to throw.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, whitespace, or contains a character other than an ASCII letter.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="innerException"/> is <see langword="null"/>.</exception>
	public static ContainerLabException Create(string code, string? message, Exception innerException) => new(FormatReason(code, message), Validated(innerException)) { Code = code };

	/// <summary>Gets whether this failure's <see cref="Code"/> identifies a condition that a retry cannot fix.</summary>
	/// <value><see langword="true"/> when <see cref="ContainerLabErrorCodes.IsNonRetriableCode(string?)"/> is <see langword="true"/> for <see cref="Code"/>; otherwise <see langword="false"/>, including when <see cref="Code"/> is <see langword="null"/>.</value>
	public bool IsNonRetriable => ContainerLabErrorCodes.IsNonRetriableCode(Code);

	/// <summary>
	/// Formats a failure reason as <c>[CLAB:&lt;Code&gt;] message</c>.
	/// </summary>
	/// <param name="code">The failure code. Must contain only ASCII letters.</param>
	/// <param name="message">The human-readable detail, or <see langword="null"/> or empty for a reason that is only the code.</param>
	/// <returns>The formatted, bounded, and scrubbed reason.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is <see langword="null"/>, empty, whitespace, or contains a character other than an ASCII letter.</exception>
	public static string FormatReason(string code, string? message)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(code);
		if (!code.All(char.IsAsciiLetter))
		{
			throw new ArgumentException("The code must contain only ASCII letters.", nameof(code));
		}

		string bounded = Bound(message);
		return bounded.Length == 0 ? $"{REASON_PREFIX}{code}]" : $"{REASON_PREFIX}{code}] {bounded}";
	}

	/// <summary>
	/// Attempts to read the <c>[CLAB:&lt;Code&gt;]</c> code back out of a failure reason.
	/// </summary>
	/// <param name="reason">The failure reason, or <see langword="null"/>.</param>
	/// <param name="code">When this method returns <see langword="true"/>, the recognized code; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="reason"/> contains a <c>[CLAB:&lt;Code&gt;]</c> prefix whose code is one of <see cref="ContainerLabErrorCodes"/>; otherwise, <see langword="false"/>.</returns>
	public static bool TryParseCode(string? reason, [NotNullWhen(true)] out string? code)
	{
		code = null;
		if (string.IsNullOrEmpty(reason))
		{
			return false;
		}

		int prefix = reason.IndexOf(REASON_PREFIX, StringComparison.Ordinal);
		if (prefix < 0)
		{
			return false;
		}

		int codeStart = prefix + REASON_PREFIX.Length;
		int codeEnd = codeStart;
		while (codeEnd < reason.Length && char.IsAsciiLetter(reason[codeEnd]))
		{
			codeEnd++;
		}

		if (codeEnd == codeStart || codeEnd >= reason.Length || reason[codeEnd] != ']')
		{
			return false;
		}

		string candidate = reason[codeStart..codeEnd];
		if (!ContainerLabErrorCodes.IsKnown(candidate))
		{
			return false;
		}

		code = candidate;
		return true;
	}

	/// <summary>
	/// Attempts to read a <see cref="Code"/> from an exception, including one wrapped in an <see cref="AggregateException"/> or an inner-exception chain.
	/// </summary>
	/// <param name="exception">The exception, or <see langword="null"/>.</param>
	/// <param name="code">When this method returns <see langword="true"/>, the recognized code; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if a <see cref="ContainerLabException"/> with a recognized <see cref="Code"/> was found in <paramref name="exception"/> or its inner-exception chain; otherwise, <see langword="false"/>.</returns>
	public static bool TryGetCode(Exception? exception, [NotNullWhen(true)] out string? code) => TryGetCodeCore(exception, 0, out code);

	private static Exception Validated(Exception innerException)
	{
		ArgumentNullException.ThrowIfNull(innerException);
		return innerException;
	}

	private static bool TryGetCodeCore(Exception? exception, int depth, [NotNullWhen(true)] out string? code)
	{
		code = null;
		if (exception is null || depth > 16)
		{
			return false;
		}

		if (exception is ContainerLabException { Code: { } ownCode } && ContainerLabErrorCodes.IsKnown(ownCode))
		{
			code = ownCode;
			return true;
		}

		if (exception is AggregateException aggregate)
		{
			foreach (Exception inner in aggregate.InnerExceptions)
			{
				if (TryGetCodeCore(inner, depth + 1, out code))
				{
					return true;
				}
			}
		}

		return TryGetCodeCore(exception.InnerException, depth + 1, out code);
	}

	private static string Bound(string? message)
	{
		if (string.IsNullOrEmpty(message))
		{
			return string.Empty;
		}

		string oneLine = NeutralizeControlCharacters(message).Replace(REASON_PREFIX, FORGED_PREFIX_REPLACEMENT, StringComparison.Ordinal);
		return oneLine.Length <= MAX_MESSAGE_LENGTH ? oneLine : $"{oneLine.AsSpan(0, MAX_MESSAGE_LENGTH - 3)}...";
	}

	// A minimal, self-contained neutralizer (ContainerLab cannot reference NetTiller.Workflow.Steps's internal NetTillerOutputPolicy, whose Bound method it otherwise mirrors): every C0/C1
	// control character and the Unicode line/paragraph separators become a single space, and a CR LF pair collapses to one space, so a message built from
	// external text (containerlab stderr, a topology field) cannot inject a line break or escape sequence into a log line.
	private static string NeutralizeControlCharacters(string value)
	{
		StringBuilder? builder = null;
		for (int index = 0; index < value.Length; index++)
		{
			char current = value[index];
			bool isControl = current is < ' ' or (>= '\u007f' and <= '\u009f')or (char)0x2028 or (char)0x2029;
			if (!isControl)
			{
				builder?.Append(current);
				continue;
			}

			builder ??= new StringBuilder(value, 0, index, value.Length);
			builder.Append(' ');
			if (current == '\r' && index + 1 < value.Length && value[index + 1] == '\n')
			{
				index++;
			}
		}

		return builder?.ToString() ?? value;
	}
}
