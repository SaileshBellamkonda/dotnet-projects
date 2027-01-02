// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform.Internal;

/// <summary>The program could not be started, so it did nothing.</summary>
/// <param name="message">The message, which holds no path.</param>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "It never leaves the steps.")]
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "It is made in one place, with a message.")]
internal sealed class ProgramNotStartedException(string message) : InvalidOperationException(message);
