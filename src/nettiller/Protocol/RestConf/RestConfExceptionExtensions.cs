// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Reads what a device reported from the failure of a RESTCONF call.
/// </summary>
public static class RestConfExceptionExtensions
{
	// Beside the exception and not in its Data, which loggers write out.
	private static readonly ConditionalWeakTable<Exception, IReadOnlyList<RestConfError>> _errors = new();

	/// <summary>Gets the errors that the device reported for the call that failed with this exception.</summary>
	/// <param name="exception">The exception that the call threw.</param>
	/// <returns>At most eight errors, in the order of the device; empty when the device sent no <c>errors</c> body.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<RestConfError> GetRestConfErrors(this Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return _errors.TryGetValue(exception, out IReadOnlyList<RestConfError>? errors) ? errors : [];
	}

	internal static void Keep(Exception exception, IReadOnlyList<RestConfError> errors)
	{
		if (errors.Count > 0)
		{
			_errors.AddOrUpdate(exception, errors);
		}
	}
}
