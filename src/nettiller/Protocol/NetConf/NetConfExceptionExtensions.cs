// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// What a failure of a NETCONF operation holds of the <c>rpc-error</c> elements of the device.
/// </summary>
/// <remarks>Every text of an error is the device's, so none of it belongs in a log.</remarks>
/// <example>
/// <code>
/// catch (DeviceBusyException exception) when (exception.GetNetConfLockOwner() is { } session)
/// {
///     // Another session holds the lock.
/// }
/// </code>
/// </example>
public static class NetConfExceptionExtensions
{
	private static readonly ConditionalWeakTable<Exception, IReadOnlyList<NetConfRpcError>> _errors = new();

	private static readonly ConditionalWeakTable<Exception, string> _persistIds = new();

	/// <summary>Gets the errors and warnings of the reply that caused a failure.</summary>
	/// <param name="exception">The failure.</param>
	/// <returns>The errors, or an empty list when the failure is not one of a reply.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="exception"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<NetConfRpcError> GetNetConfErrors(this Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return _errors.TryGetValue(exception, out IReadOnlyList<NetConfRpcError>? errors) ? errors : [];
	}

	/// <summary>Gets the session that holds a lock that was denied.</summary>
	/// <param name="exception">The failure.</param>
	/// <returns>The session id, 0 for a holder that is no NETCONF session, or <see langword="null"/> when the failure names none.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="exception"/> is <see langword="null"/>.</exception>
	public static uint? GetNetConfLockOwner(this Exception exception) =>
		exception.GetNetConfErrors().FirstOrDefault(static error => error.Tag == "lock-denied")?.LockOwner;

	/// <summary>Gets the persist token of a confirmed commit whose outcome is unknown.</summary>
	/// <param name="exception">The failure.</param>
	/// <returns>The token to confirm or cancel the commit with, or <see langword="null"/>. Without a confirmation the device reverts at the timeout.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="exception"/> is <see langword="null"/>.</exception>
	public static string? GetNetConfPersistId(this Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return _persistIds.TryGetValue(exception, out string? token) ? token : null;
	}

	internal static void Keep(Exception exception, IReadOnlyList<NetConfRpcError> errors) => _errors.AddOrUpdate(exception, errors);

	internal static void KeepPersistId(Exception exception, string token) => _persistIds.AddOrUpdate(exception, token);
}
