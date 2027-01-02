// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>A queue or subscription that requires sessions, which a consumer does not read.</summary>
/// <param name="message">What is wrong and with which source.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Thrown with a message only, inside the library.")]
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "It never leaves the library: the host sees an InvalidOperationException.")]
internal sealed class ServiceBusSessionRequiredException(string message) : Exception(message);
