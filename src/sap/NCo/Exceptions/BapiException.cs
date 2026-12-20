// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo.Exceptions;

/// <summary>
/// The exception that is thrown when a BAPI returns an error or abort message.
/// </summary>
public sealed class BapiException : InvalidOperationException
{
	/// <summary>Initializes a new instance of the <see cref="BapiException"/> class.</summary>
	public BapiException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="BapiException"/> class with a message.</summary>
	/// <param name="message">The message.</param>
	public BapiException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="BapiException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public BapiException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="BapiException"/> class from the messages of a BAPI.</summary>
	/// <param name="functionName">The name of the BAPI.</param>
	/// <param name="messages">All its messages, of which at least one is an error.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="messages"/> is <see langword="null"/>.</exception>
	public BapiException(string functionName, IReadOnlyList<BapiMessage> messages)
		: base(Describe(functionName, messages))
	{
		Messages = messages;
	}

	/// <summary>Gets the messages that the BAPI returned.</summary>
	/// <value>All messages, warnings included; empty when the exception was not created from a BAPI.</value>
	public IReadOnlyList<BapiMessage> Messages { get; } = [];

	/// <summary>Builds the exception message from the first error.</summary>
	/// <param name="functionName">The name of the BAPI.</param>
	/// <param name="messages">The messages.</param>
	/// <returns>The message.</returns>
	private static string Describe(string functionName, IReadOnlyList<BapiMessage> messages)
	{
		ArgumentNullException.ThrowIfNull(messages);

		BapiMessage? first = messages.FirstOrDefault(static message => message.IsError);
		return first is null
			? $"{functionName} failed."
			: $"{functionName} failed with {first.MessageType} {first.Id} {first.Number}: {first.Message}";
	}
}
