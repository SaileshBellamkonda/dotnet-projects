// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Calls the members of the Cisco ASA driver that no assembly but a subclass or reflection can call: the two protected hooks that the driver class overrides, and the private static helper that writes the one log message of the package. The driver is sealed and the test
/// project is not granted the internals of NetTiller.Core, so a test that wants to hand a hook an argument that the engine never would (a missing context) reaches it by reflection.
/// </summary>
/// <remarks>
/// Every method takes the driver and the arguments as they are and returns what the member returns; a failure that the member throws comes out as itself and not wrapped in a <see cref="TargetInvocationException"/>.
/// </remarks>
internal static class ProtectedDriverMembers
{
	private const BindingFlags HOOK = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags HELPER = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	/// <summary>Calls <c>PrepareAsync(DriverContext, CancellationToken)</c>.</summary>
	/// <param name="driver">The driver.</param>
	/// <param name="context">The context, which may be <see langword="null"/> on purpose.</param>
	/// <param name="cancellationToken">The token.</param>
	/// <returns>A task that completes when the hook does.</returns>
	public static Task PrepareAsync(CiscoAsaDriver driver, DriverContext? context, CancellationToken cancellationToken) =>
		InvokeAsync(driver, "PrepareAsync", [typeof(DriverContext), typeof(CancellationToken)], [context, cancellationToken]);

	/// <summary>Calls <c>EnterEnableAsync(DriverContext, string, CancellationToken)</c>.</summary>
	/// <param name="driver">The driver.</param>
	/// <param name="context">The context, which may be <see langword="null"/> on purpose.</param>
	/// <param name="command">The command that enters the mode, which may be <see langword="null"/>.</param>
	/// <param name="cancellationToken">The token.</param>
	/// <returns>A task that completes when the hook does.</returns>
	public static Task EnterEnableAsync(CiscoAsaDriver driver, DriverContext? context, string? command, CancellationToken cancellationToken) =>
		InvokeAsync(driver, "EnterEnableAsync", [typeof(DriverContext), typeof(string), typeof(CancellationToken)], [context, command, cancellationToken]);

	/// <summary>Calls <c>IgnoredFailure(ILogger, Exception, string)</c>, the private static helper that writes the message of the ignored failure and swallows a fault of the logger.</summary>
	/// <param name="logger">The logger, which may be <see langword="null"/> on purpose.</param>
	/// <param name="exception">The failure that was ignored, which may be <see langword="null"/> on purpose.</param>
	/// <param name="deviceType">The name of the platform, which may be <see langword="null"/> on purpose.</param>
	public static void IgnoredFailure(ILogger? logger, Exception? exception, string? deviceType)
	{
		MethodInfo helper = typeof(CiscoAsaDriver).GetMethod("IgnoredFailure", HELPER, binder: null, types: [typeof(ILogger), typeof(Exception), typeof(string)], modifiers: null)
			?? throw new InvalidOperationException("The driver declares no helper 'IgnoredFailure' with these parameters.");
		try
		{
			_ = helper.Invoke(null, [logger, exception, deviceType]);
		}
		catch (TargetInvocationException failure) when (failure.InnerException is not null)
		{
			ExceptionDispatchInfo.Capture(failure.InnerException).Throw();
			throw;
		}
	}

	private static Task InvokeAsync(CiscoAsaDriver driver, string name, Type[] parameters, object?[] arguments)
	{
		MethodInfo hook = typeof(CiscoAsaDriver).GetMethod(name, HOOK, binder: null, types: parameters, modifiers: null)
			?? throw new InvalidOperationException($"The driver declares no hook '{name}' with these parameters.");
		try
		{
			// The hooks are async methods, so a failure of one comes back in the task they return and never out of the call.
			object? result = hook.Invoke(driver, arguments);
			return result switch
			{
				ValueTask plain => plain.AsTask(),
				ValueTask<string> text => text.AsTask(),
				_ => throw new InvalidOperationException($"The hook '{name}' returns neither a ValueTask nor a ValueTask of a string."),
			};
		}
		catch (TargetInvocationException failure) when (failure.InnerException is not null)
		{
			ExceptionDispatchInfo.Capture(failure.InnerException).Throw();
			throw;
		}
	}
}
