// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// What may be said about a failure in a log entry, a span or a report without risking text that a device or a peer supplied: type names, the classification of the failure, and a short fixed message.
/// </summary>
/// <remarks>
/// <para>
/// A diagnostic is produced by <see cref="DeviceExceptionSanitizer.Describe"/>. It never carries the message of an exception that NetTiller did not raise itself, the message of an inner exception, the stack trace, or the
/// <see cref="Exception.Data"/> of any exception, because SSH, socket and parser libraries build those from what the peer sent.
/// </para>
/// </remarks>
public sealed record DeviceFailureDiagnostic
{
	/// <summary>Gets the type name of the outermost exception, for example <c>DeviceConnectionException</c>.</summary>
	/// <value>A name made of letters, digits and <c>_</c>, <c>`</c>, <c>+</c>, <c>.</c>; a socket failure also names its error code in parentheses.</value>
	public required string ExceptionType { get; init; }

	/// <summary>Gets the type names of the exceptions of the chain, outermost first (inner exceptions and the members of an aggregate, depth first).</summary>
	/// <value>At most sixteen names; see <see cref="IsChainTruncated"/>.</value>
	public required IReadOnlyList<string> ChainTypes { get; init; }

	/// <summary>Gets whether the chain had more exceptions than <see cref="ChainTypes"/> lists, was longer than the inspection limit, or could not be read to its end.</summary>
	/// <value><see langword="true"/> when the chain is cut short.</value>
	public bool IsChainTruncated { get; init; }

	/// <summary>Gets whether the outermost exception is a cancellation (<see cref="OperationCanceledException"/> or a type derived from it).</summary>
	/// <value><see langword="true"/> for a cancellation.</value>
	public bool IsCanceled { get; init; }

	/// <summary>Gets whether the failure is classified: a <see cref="NetTillerException"/> was found in the chain, or a
	/// classifier of failures (<see cref="IFailureClassifier"/>) knows an exception of it. That is where
	/// <see cref="FailureKind"/>, <see cref="IsRetriable"/> and <see cref="StateImpact"/> come from.</summary>
	/// <value><see langword="false"/> when the chain holds no NetTiller failure and no classifier knows it; the three classifications then hold their fail-closed defaults.</value>
	public bool IsClassified { get; init; }

	/// <summary>Gets the category of the failure.</summary>
	/// <value>The kind of the first NetTiller failure in the chain, otherwise the kind that a classifier gives, otherwise <see cref="NetTillerFailureKind.Unknown"/>.</value>
	public NetTillerFailureKind FailureKind { get; init; }

	/// <summary>Gets whether repeating the failed operation can succeed.</summary>
	/// <value>The value of the first NetTiller failure in the chain, otherwise <see langword="false"/>.</value>
	public bool IsRetriable { get; init; }

	/// <summary>Gets what the failed operation did to the state of the device.</summary>
	/// <value>The impact of the first NetTiller failure in the chain, otherwise <see cref="DeviceStateImpact.Unknown"/> (the safe assumption).</value>
	public DeviceStateImpact StateImpact { get; init; } = DeviceStateImpact.Unknown;

	/// <summary>Gets the message of the first NetTiller failure in the chain, when that failure is a type of this assembly and so has a fixed message.</summary>
	/// <value>A single line of at most 256 characters, or <see langword="null"/> when the chain holds no such failure. A failure type defined elsewhere (a plugin, an application) has no message here.</value>
	public string? Message { get; init; }

	/// <summary>Formats the diagnostic as one line that is safe to log.</summary>
	/// <returns>The type name, the classification, the fixed message when there is one, and the chain when it has more than one exception.</returns>
	public override string ToString()
	{
		StringBuilder text = new();
		text.Append(ExceptionType);
		if (IsClassified)
		{
			text.Append(CultureInfo.InvariantCulture, $" [{FailureKind}, retriable={IsRetriable}, impact={StateImpact}]");
		}
		else if (IsCanceled)
		{
			text.Append(" [canceled]");
		}

		if (Message is not null)
		{
			text.Append(": ").Append(Message);
		}

		if (ChainTypes.Count > 1 || IsChainTruncated)
		{
			text.Append("; chain: ").AppendJoin(" > ", ChainTypes);
			if (IsChainTruncated)
			{
				text.Append(" > ...");
			}
		}

		return text.ToString();
	}
}
