// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Turns any exception into what may be logged, put on a span or reported without risking text that a device or a peer supplied.
/// </summary>
/// <remarks>
/// <para>
/// The libraries under NetTiller (an SSH client, a socket, a parser) build the messages of some of their exceptions from what the peer sent: the description of a disconnect, the reason a channel was refused, the error
/// line of a file transfer server. An <see cref="ILogger"/> prints the whole <see cref="Exception.ToString"/>, including every inner exception, so an exception that is handed to a logger as it is can carry that
/// text into a log store. This class is the one place that decides what is safe, with an allow-list instead of a list of known offenders: it trusts the message of an exception only when the exception is a
/// <see cref="NetTillerException"/> of this assembly, whose messages are fixed text by contract, and it reports every other exception by its type name alone (a socket failure also by its error code, an enumeration and not
/// text). It does not know any SSH type and does not need to; the plugins that talk to a library wrap its exceptions in the exceptions of this assembly and attach a stand-in without text as the inner exception.
/// Because the message of an exception of this assembly is trusted as it is, a protocol package that throws one from a typed operation builds the message from fixed text, or from text that it has scrubbed of secrets; a
/// payload is never part of a message. The client and the operation runner mask the secrets of the credential domain and of the call in such a message as well, before they keep it.
/// </para>
/// <para>
/// <see cref="Describe"/> answers with a <see cref="DeviceFailureDiagnostic"/> for logs, span attributes and reports. <see cref="ForLog"/> answers with an exception for the code that still has to hand an exception to a
/// logger: the original when the whole chain is trusted, otherwise a stand-in whose message is the one line of the diagnostic. Both walk the chain (inner exceptions and the members of an aggregate) iteratively and stop after
/// 64 exceptions, so a cyclic or hostile chain cannot hang or overflow the caller, and neither throws for an exception whose properties throw. Neither reads <see cref="Exception.Data"/>.
/// </para>
/// <para>
/// A caller that records a failure puts <see cref="DeviceFailureDiagnostic"/> fields in the template of a log entry (never the exception object) and the bounded <c>error.type</c> on the span; the exception object
/// itself is passed to a logger only through <see cref="ForLog"/>.
/// </para>
/// </remarks>
public static class DeviceExceptionSanitizer
{
	/// <summary>The most exceptions of one chain that are inspected; a longer or cyclic chain is cut off and reported as truncated.</summary>
	private const int MAX_CHAIN_LENGTH = 64;

	/// <summary>The most type names a diagnostic lists.</summary>
	private const int MAX_REPORTED_TYPES = 16;

	/// <summary>The most characters of a type name.</summary>
	private const int MAX_TYPE_NAME_LENGTH = 96;

	/// <summary>The most characters of a message a diagnostic carries.</summary>
	private const int MAX_MESSAGE_LENGTH = 256;

	private const string ELLIPSIS = "...";

	/// <summary>Describes an exception and its chain without any text a peer could have supplied.</summary>
	/// <param name="exception">The exception that was caught.</param>
	/// <param name="classifier">The classifiers of failures of the container (<see cref="IFailureClassifier"/>), or
	/// <see langword="null"/> for none. They are asked only when the chain holds no failure of NetTiller, which classifies
	/// itself, and never when the exception is a cancellation, which stays unclassified, nor about the message.</param>
	/// <returns>The diagnostic: type names, the classification of the first NetTiller failure in the chain (or, when there
	/// is none, the classification that <paramref name="classifier"/> gives the first exception of the chain it knows), and
	/// the message of that failure when it is a type of this assembly.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sanitizer runs while another failure is being reported: a hostile exception whose properties throw must not replace it.")]
	public static DeviceFailureDiagnostic Describe(Exception exception, IFailureClassifier? classifier = null) => DescribeMasked(exception, classifier, mask: null);

	/// <summary>Describes a failure as <see cref="Describe"/> does, with the secrets masked in the message that it keeps.</summary>
	/// <param name="exception">The failure.</param>
	/// <param name="classifier">The classifiers of failures of the container, or <see langword="null"/> for none.</param>
	/// <param name="mask">What masks the secrets of the call in the message, asked only when there is a message to keep, or <see langword="null"/> for none. When it fails, no message is kept.</param>
	/// <returns>The description.</returns>
	internal static DeviceFailureDiagnostic DescribeMasked(Exception exception, IFailureClassifier? classifier, Func<string, string>? mask)
	{
		ArgumentNullException.ThrowIfNull(exception);

		List<string> types = [];
		List<Exception> visited = [];
		NetTillerException? source = null;
		bool truncated = false;
		int inspected = 0;
		Stack<Exception> pending = new();
		pending.Push(exception);

		while (pending.TryPop(out Exception? current))
		{
			if (++inspected > MAX_CHAIN_LENGTH)
			{
				truncated = true;
				break;
			}

			visited.Add(current);
			if (types.Count < MAX_REPORTED_TYPES)
			{
				types.Add(NameOf(current));
			}
			else
			{
				truncated = true;
			}

			if (source is null && current is NetTillerException netTiller)
			{
				source = netTiller;
			}

			try
			{
				PushInner(current, pending);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				truncated = true;
			}
		}

		FailureClassification? foreign = source is null && exception is not OperationCanceledException ? ClassificationOf(visited, classifier) : null;
		return new DeviceFailureDiagnostic
		{
			ExceptionType = types[0],
			ChainTypes = types,
			IsChainTruncated = truncated,
			IsCanceled = exception is OperationCanceledException,
			IsClassified = source is not null || foreign is not null,
			FailureKind = source?.FailureKind ?? foreign?.Kind ?? NetTillerFailureKind.Unknown,
			IsRetriable = source?.IsRetriable ?? foreign?.IsRetriable ?? false,
			StateImpact = source?.DeviceStateImpact ?? foreign?.Impact ?? DeviceStateImpact.Unknown,
			Message = source is not null && IsOwnType(source) ? BoundedMessage(source, mask) : null,
		};
	}

	// The classifiers are asked about the exceptions of the chain in the order the chain was walked, outermost first; a classifier that throws leaves the exception to nobody, because a failure is being reported.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sanitizer runs while another failure is being reported: a classifier that throws must not replace it.")]
	private static FailureClassification? ClassificationOf(List<Exception> visited, IFailureClassifier? classifier)
	{
		if (classifier is null)
		{
			return null;
		}

		foreach (Exception candidate in visited)
		{
			try
			{
				if (classifier.Classify(candidate) is { } classification)
				{
					return classification;
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}

		return null;
	}

	/// <summary>Returns the exception to hand to a logger in place of <paramref name="exception"/>.</summary>
	/// <param name="exception">The exception that was caught and is about to be logged.</param>
	/// <returns>
	/// <paramref name="exception"/> itself when it, and every exception in its chain, is a <see cref="NetTillerException"/> of this assembly (its message is fixed text and its stack trace is kept); otherwise a new exception
	/// whose message is the one line of <see cref="Describe"/> and that has no inner exception and no data, and whose stack trace is the one of <paramref name="exception"/> (a stack trace names code, not data).
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sanitizer runs while another failure is being reported: a hostile exception whose properties throw must not replace it.")]
	public static Exception ForLog(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (IsWhollyTrusted(exception))
		{
			return exception;
		}

		string? stackTrace;
		try
		{
			stackTrace = exception.StackTrace;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			stackTrace = null;
		}

		return new SanitizedFailureException(Describe(exception).ToString(), stackTrace);
	}

	private static bool IsOwnType(NetTillerException exception) => ReferenceEquals(exception.GetType().Assembly, typeof(NetTillerException).Assembly);

	/// <summary>Determines whether the chain is a plain linear chain of exceptions of this assembly, the only chain that is printed as it is.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sanitizer runs while another failure is being reported: a hostile exception whose properties throw must not replace it.")]
	private static bool IsWhollyTrusted(Exception exception)
	{
		Exception? current = exception;
		for (int depth = 0; current is not null; depth++)
		{
			if (depth >= MAX_CHAIN_LENGTH || current is not NetTillerException netTiller || !IsOwnType(netTiller))
			{
				return false;
			}

			try
			{
				current = current.InnerException;
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Pushes the inner exceptions of an exception so that the first one is visited first.</summary>
	private static void PushInner(Exception exception, Stack<Exception> pending)
	{
		if (exception is AggregateException aggregate)
		{
			ReadOnlyCollection<Exception> members = aggregate.InnerExceptions;
			for (int index = members.Count - 1; index >= 0; index--)
			{
				pending.Push(members[index]);
			}
		}
		else if (exception.InnerException is { } inner)
		{
			pending.Push(inner);
		}
	}

	/// <summary>Names an exception by its type and, for a socket failure, the error code; never by its message.</summary>
	private static string NameOf(Exception exception)
	{
		string name = Printable(exception.GetType().Name, MAX_TYPE_NAME_LENGTH);
		return exception is SocketException socket
			? $"{name}({socket.SocketErrorCode})"
			: name;
	}

	/// <summary>Keeps the characters a type name can have and cuts it to a length.</summary>
	private static string Printable(string value, int maxLength)
	{
		ReadOnlySpan<char> span = value.Length > maxLength ? value.AsSpan(0, maxLength) : value;
		return string.Create(span.Length, span.ToString(), static (destination, source) =>
		{
			for (int index = 0; index < source.Length; index++)
			{
				char c = source[index];
				destination[index] = char.IsAsciiLetterOrDigit(c) || c is '_' or '`' or '+' or '.' ? c : '_';
			}
		});
	}

	/// <summary>Reads the message of an exception of this assembly as one bounded line.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sanitizer runs while another failure is being reported: a hostile exception whose properties throw must not replace it.")]
	private static string? BoundedMessage(NetTillerException exception, Func<string, string>? mask)
	{
		string message;
		try
		{
			// Masked before it is shortened: a secret that the cut runs through would no longer be found.
			message = mask is null ? exception.Message : mask(exception.Message);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return null;
		}

		StringBuilder line = new(Math.Min(message.Length, MAX_MESSAGE_LENGTH + ELLIPSIS.Length));
		bool pendingSpace = false;
		foreach (char c in message)
		{
			if (char.IsControl(c) || char.IsWhiteSpace(c) || c is '\u2028' or '\u2029')
			{
				pendingSpace = line.Length > 0;
				continue;
			}

			if (pendingSpace)
			{
				line.Append(' ');
				pendingSpace = false;
			}

			line.Append(c);
			if (line.Length > MAX_MESSAGE_LENGTH)
			{
				line.Length = MAX_MESSAGE_LENGTH - ELLIPSIS.Length;
				line.Append(ELLIPSIS);
				break;
			}
		}

		return line.Length == 0 ? null : line.ToString();
	}
}
