// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The stand-in for an exception of the SSH stack that carries no text the device sent. It is the only form in which such a failure travels as the
/// <see cref="Exception.InnerException"/> of a NetTiller exception.
/// </summary>
/// <remarks>
/// <para>
/// The message names the type of the original and, where there is one, an enumeration that says why. It never contains the message of the original, which can hold
/// the description of a disconnect message, the reason of a refused channel, or the error line of a file transfer server.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "The stand-in only ever travels as the inner exception of a public NetTiller exception; callers never catch or name it.")]
internal sealed class SshFailureStandIn : Exception
{
	/// <summary>Initializes a new instance of the <see cref="SshFailureStandIn"/> class.</summary>
	public SshFailureStandIn()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshFailureStandIn"/> class.</summary>
	/// <param name="message">The message: a description built by <see cref="SshExceptionSanitizer"/> from type names and enumerations.</param>
	public SshFailureStandIn(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshFailureStandIn"/> class.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public SshFailureStandIn(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}

/// <summary>
/// Replaces an exception raised by the SSH stack with a stand-in that carries no text the device sent, for use as the inner exception of an exception NetTiller throws.
/// </summary>
/// <remarks>
/// <para>
/// The SSH library builds the messages of some of its exceptions from what the peer sent: the description of a disconnect message, the reason of a refused channel. NetTiller never puts such
/// a message into the message of its own exceptions, but an inner exception is part of <see cref="Exception.ToString"/>, which is what a failed workflow step, a log entry or a crash
/// report prints. The stand-in keeps only what identifies the failure and is safe to show: the type name of the original and an enumeration (the <see cref="SocketError"/> of a socket failure, the
/// reason of an SSH disconnect or of a refused channel, the failure of a key), never text.
/// </para>
/// <para>
/// What a failure means is decided from the original exception (see <see cref="SshFailureMapper"/>) before the stand-in is attached; nothing downstream inspects the inner type. An
/// <see cref="OperationCanceledException"/> is returned as it is: it carries no text from the device and callers treat it specially.
/// </para>
/// </remarks>
internal static class SshExceptionSanitizer
{
	/// <summary>Returns the exception to attach as the inner exception of a NetTiller exception.</summary>
	/// <param name="exception">The exception the SSH stack (or the socket under it) raised.</param>
	/// <returns><paramref name="exception"/> itself when it is an <see cref="OperationCanceledException"/>; an exception that is already a stand-in; otherwise a new <see cref="SshFailureStandIn"/> that names the original type and nothing else.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	internal static Exception Sanitize(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return exception switch
		{
			OperationCanceledException or SshFailureStandIn => exception,
			_ => new SshFailureStandIn($"{Describe(exception)}: the message of the original exception is withheld because it can carry text sent by the device."),
		};
	}

	/// <summary>Names an exception by its type and, where there is one, the enumeration that says why; never by its message.</summary>
	/// <param name="exception">The exception.</param>
	/// <returns>A short description made of type names and enumeration names only.</returns>
	internal static string Describe(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		string detail = exception switch
		{
			SocketException socket => $" ({socket.SocketErrorCode})",
			SshDisconnectedException { DisconnectReason: { } reason } => $" ({reason})",
			SshChannelOpenException refused => $" ({refused.FailureReason})",
			SshKeyException key => $" ({key.Failure})",
			_ => string.Empty,
		};

		return $"{exception.GetType().Name}{detail}";
	}
}
