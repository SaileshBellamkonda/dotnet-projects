// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Classifies an exception that NetTiller did not raise: it tells the consumers of a failure what category it is, whether repeating can succeed, and what it did to the device.
/// </summary>
/// <remarks>
/// <para>
/// The exceptions of NetTiller classify themselves (<see cref="NetTillerException.FailureKind"/>, <see cref="NetTillerException.IsRetriable"/>, <see cref="NetTillerException.DeviceStateImpact"/>), from a table that
/// no container can change. A failure from a library under NetTiller, or from a package, is foreign: without help it is unclassified, which is the safe assumption but not a useful one, because the connect retry does not
/// repeat it and the workflow steps report it as an unknown failure. A classifier adds what the host or the package knows. Classifiers form an ordered chain (<see cref="FailureClassifierChain"/>) that is asked in
/// registration order (<see cref="FailureClassifierBuilderExtensions.AddFailureClassifier{T}"/>), the first one that knows the exception decides, and an exception that no classifier knows keeps the
/// classification it has: the table for an exception of NetTiller, the safe assumption for any other.
/// </para>
/// <para>
/// A classifier is consumer-side only. The properties of <see cref="NetTillerException"/> do not consult it, because an exception cannot reach the container, and an exception of NetTiller is never put to a classifier:
/// the consumers ask the chain for the failures they handle, which are not exceptions of NetTiller. The connect retry of
/// the resilience package asks it, over the whole exception tree (<see cref="FailureClassifierChain.ClassifyTree"/>),
/// and so do the telemetry and the audit trail of an operation (the error type of
/// its span and the failure kind of its audit event) and the failure mappers of the workflow steps and of the DTFx
/// activities, which the container gives it. An implementation must be thread-safe, must not throw, and must not read
/// or return the message of the exception, which can hold what a device sent.
/// </para>
/// </remarks>
public interface IFailureClassifier
{
	/// <summary>Classifies an exception that was caught.</summary>
	/// <param name="exception">The exception.</param>
	/// <returns>The classification when this classifier knows the exception; <see langword="null"/> to leave it to the next classifier of the chain.</returns>
	FailureClassification? Classify(Exception exception);
}
