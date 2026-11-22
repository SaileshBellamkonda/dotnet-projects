// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Acme;

/// <summary>The exception of a protocol package that is not one of NetTiller's own, declared below the protocol namespace.</summary>
/// <param name="message">The message, which stands for text that a device sent.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A test double with the one constructor that the tests use.")]
internal sealed class AcmeTransportException(string message) : Exception(message);
