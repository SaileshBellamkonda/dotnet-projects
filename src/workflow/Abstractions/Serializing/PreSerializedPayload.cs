// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// A payload that is already serialized and must be stored byte-for-byte.
/// </summary>
/// <param name="Text">The exact text to store, or <see langword="null"/> for no payload.</param>
/// <remarks>
/// <strong>Exists because "already serialized" and "a string payload" are indistinguishable otherwise.</strong>
/// Every entry point that accepts a payload takes <see cref="object"/> and serializes it, which is right for a
/// caller handing over a domain object — but a caller forwarding bytes it received from somewhere else, like a
/// REST API, has a <see cref="string"/> that is already JSON. Serializing that produces a JSON <em>string
/// literal</em>: <c>{"n":1}</c> becomes <c>"{\"n\":1}"</c>, and the workflow receives quoted, escaped text where
/// it expected an object.
/// <para>
/// The corruption is silent in both directions. Nothing throws, the payload round-trips consistently, and the
/// only symptom is a workflow whose deserialize fails or — worse — succeeds into the wrong shape. Wrapping makes
/// the intent explicit at the call site instead of depending on the runtime type of an <see cref="object"/>.
/// </para>
/// </remarks>
public readonly record struct PreSerializedPayload(string? Text);
