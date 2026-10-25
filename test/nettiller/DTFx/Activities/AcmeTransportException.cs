// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Acme;

/// <summary>
/// Mimics the exception of a transport written outside this repository that names its namespace the way a protocol package does.
/// </summary>
/// <param name="message">The message, which such a transport can build from what the device sent.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A test double with the one constructor that the tests use.")]
internal sealed class AcmeTransportException(string message) : Exception(message);
