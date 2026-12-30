// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Replaces an exception, or any exception in its chain, that comes from a transport (the SSH stack, a socket, a stream or a
/// protocol package) with a stand-in that carries no text a device sent, before
/// <see cref="NetTillerActivityLog.UnclassifiedFailure"/> logs it whole.
/// </summary>
/// <remarks>
/// <para>
/// An unclassified failure is a defect, so <see cref="NetTillerActivityLog.UnclassifiedFailure"/> logs it with its full exception
/// object: <see cref="Exception.ToString"/>, which a log entry and a crash report both print in full, including every inner
/// exception. A transport can build an exception message from what the device or the network peer sent (the description of a disconnect
/// message and the error line of an SCP server are examples), so this class checks every exception at the one place in the
/// activity layer that can print one whole.
/// </para>
/// <para>
/// An exception counts as one of a transport when it is a <see cref="SocketException"/>; an <see cref="IOException"/>, which a
/// stream transport raises, other than the file system ones (<see cref="FileNotFoundException"/>,
/// <see cref="DirectoryNotFoundException"/>, <see cref="DriveNotFoundException"/>, <see cref="FileLoadException"/> and
/// <see cref="PathTooLongException"/>), which are ordinary defects; or a type declared in a namespace at or below <c>GoldBull.Ssh</c> (the SSH library the SSH package
/// uses), below <c>GoldBull.NetTiller.Protocol</c> or in <c>Renci.SshNet</c> (for a transport of an application's own). The namespaces are compared as text, so this project needs no
/// reference to a protocol package. A protocol package therefore marks an exception of its own as one that can carry device
/// text by declaring it below <c>GoldBull.NetTiller.Protocol</c> or by deriving it from <see cref="IOException"/>. The chain
/// walked is the inner exceptions and, for an <see cref="AggregateException"/>, every member. An exception that a protocol
/// package already sanitized is sanitized again here: this class cannot tell such a stand-in apart from an unsanitized one,
/// and replacing a message that is already safe is harmless.
/// </para>
/// <para>
/// A secret of the credential domain can be in the text of a defect as well (an exception whose message was built from a value that included a password). When a scrubber is given and the text of the
/// exception, with its inner exceptions and stack trace, contains one of its secrets, the exception is replaced by a stand-in with the type name and the scrubbed message of the exception itself, and
/// nothing else of it. The same holds for a secret of the call that failed, as a password that a credential provider answered with
/// (<see cref="SecretMasker.MaskForFailure"/>).
/// </para>
/// </remarks>
internal static class ActivityLogExceptionSanitizer
{
	/// <summary>The most exceptions <see cref="ForLog"/> inspects in one chain; a longer or cyclic chain is treated as unsafe.</summary>
	private const int MAX_CHAIN_LENGTH = 64;

	/// <summary>The namespace at or below which the protocol packages declare their types.</summary>
	private const string PROTOCOL_NAMESPACE = "GoldBull.NetTiller.Protocol";

	/// <summary>The namespace at or below which the SSH library declares its types.</summary>
	private const string SSH_NAMESPACE = "GoldBull.Ssh";

	/// <summary>Returns the exception to pass to a logger in place of <paramref name="exception"/>.</summary>
	/// <param name="exception">The exception that was caught and is about to be logged.</param>
	/// <param name="scrubber">The scrubber of the secrets of the credential domain, or <see langword="null"/> to check the chain for transport exceptions only.</param>
	/// <returns>
	/// <paramref name="exception"/> itself when neither it nor any exception in its chain (inner exceptions, the members of an
	/// <see cref="AggregateException"/>) comes from a transport (see the remarks of the class), and its text holds no secret of <paramref name="scrubber"/> and none of the failed call;
	/// otherwise a new <see cref="InvalidOperationException"/> whose message names only the type of the offending exception (and, when the
	/// offender is an inner exception, also the type of <paramref name="exception"/>), or, for a secret, the type and the scrubbed message of <paramref name="exception"/>, with no stack trace or inner
	/// exception of the original.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	internal static Exception ForLog(Exception exception, SecretMasker? scrubber = null)
	{
		ArgumentNullException.ThrowIfNull(exception);

		Exception? offender = FindUnsafe(exception);
		if (offender is not null)
		{
			return new InvalidOperationException(ReferenceEquals(offender, exception)
				? $"{offender.GetType().Name}: the message is withheld because it can carry text sent by the device."
				: $"{exception.GetType().Name} caused by {offender.GetType().Name}: the messages of both are withheld because they can carry text sent by the device.");
		}

		string text = exception.ToString();
		if (!string.Equals(Mask(exception, scrubber, text), text, StringComparison.Ordinal))
		{
			string message = Mask(exception, scrubber, exception.Message) ?? "the message is withheld because the secrets of the call cannot be read";
			return new InvalidOperationException($"{exception.GetType().Name}: {message} (The stack trace and the inner exceptions are withheld because the text of the exception held a secret.)");
		}

		return exception;
	}

	// The secrets of the domain, which the scrubber holds, and those of the call that failed; null when the latter cannot be read.
	private static string? Mask(Exception exception, SecretMasker? scrubber, string text) =>
		SecretMasker.MaskForFailure(exception, scrubber is null ? text : scrubber.Mask(text));

	/// <summary>Finds the first exception of the chain that must not be printed, or the one where the chain grows beyond <see cref="MAX_CHAIN_LENGTH"/>.</summary>
	private static Exception? FindUnsafe(Exception root)
	{
		Stack<Exception> pending = new();
		pending.Push(root);
		int inspected = 0;

		while (pending.TryPop(out Exception? current))
		{
			if (++inspected > MAX_CHAIN_LENGTH || IsFromTransport(current))
			{
				return current;
			}

			if (current is AggregateException aggregate)
			{
				foreach (Exception member in aggregate.InnerExceptions)
				{
					pending.Push(member);
				}
			}
			else if (current.InnerException is not null)
			{
				pending.Push(current.InnerException);
			}
		}

		return null;
	}

	private static bool IsFromTransport(Exception exception)
	{
		if (exception is SocketException or (IOException and not (FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException or FileLoadException or PathTooLongException)))
		{
			return true;
		}

		string declaredIn = exception.GetType().Namespace ?? string.Empty;
		return declaredIn.StartsWith("Renci.SshNet", StringComparison.Ordinal)
			|| string.Equals(declaredIn, SSH_NAMESPACE, StringComparison.Ordinal)
			|| declaredIn.StartsWith(SSH_NAMESPACE + ".", StringComparison.Ordinal)
			|| string.Equals(declaredIn, PROTOCOL_NAMESPACE, StringComparison.Ordinal)
			|| declaredIn.StartsWith(PROTOCOL_NAMESPACE + ".", StringComparison.Ordinal);
	}
}
