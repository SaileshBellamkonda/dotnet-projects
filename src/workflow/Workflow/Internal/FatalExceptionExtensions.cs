// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Classifies an exception the CLR itself considers unrecoverable, so a broad <c>catch</c> can let it propagate
/// instead of swallowing or retrying something the process cannot meaningfully continue from.
/// </summary>
internal static class FatalExceptionExtensions
{
	/// <summary>Reports whether <paramref name="exception"/> should never be caught by a broad exception filter.</summary>
	/// <param name="exception">The exception to classify.</param>
	/// <returns><see langword="true"/> for an out-of-memory, stack-overflow, or access-violation exception.</returns>
	public static bool IsFatal(this Exception exception)
		=> exception is OutOfMemoryException or StackOverflowException or AccessViolationException;
}
