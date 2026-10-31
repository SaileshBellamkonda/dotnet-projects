// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.ExceptionServices;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Calls the protected hooks of the Fortinet driver, which the driver class overrides and which no assembly but a subclass can call: the driver is sealed and the test project is not granted the internals of NetTiller.Core, so a test that wants to
/// hand a hook an argument that the engine never would (a missing context, a missing record) reaches it by reflection.
/// </summary>
/// <remarks>
/// Every method takes the driver and the arguments of the hook as they are and returns what the hook returns; a failure that the hook throws comes out as itself and not wrapped in a <see cref="TargetInvocationException"/>.
/// </remarks>
internal static class ProtectedDriverMembers
{
	private const BindingFlags HOOK = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	/// <summary>Calls <c>PrepareAsync(DriverContext, CancellationToken)</c>.</summary>
	/// <param name="driver">The driver.</param>
	/// <param name="context">The context, which may be <see langword="null"/> on purpose.</param>
	/// <param name="cancellationToken">The token.</param>
	/// <returns>A task that completes when the hook does.</returns>
	public static Task PrepareAsync(FortinetDriver driver, DriverContext? context, CancellationToken cancellationToken) =>
		InvokeAsync(driver, "PrepareAsync", [typeof(DriverContext), typeof(CancellationToken)], [context, cancellationToken]);

	/// <summary>Calls <c>CleanupAsync(DriverContext, CancellationToken)</c>.</summary>
	/// <param name="driver">The driver.</param>
	/// <param name="context">The context, which may be <see langword="null"/> on purpose.</param>
	/// <param name="cancellationToken">The token.</param>
	/// <returns>A task that completes when the hook does.</returns>
	public static Task CleanupAsync(FortinetDriver driver, DriverContext? context, CancellationToken cancellationToken) =>
		InvokeAsync(driver, "CleanupAsync", [typeof(DriverContext), typeof(CancellationToken)], [context, cancellationToken]);

	/// <summary>Calls <c>EnterConfigAsync(DriverContext, string, CancellationToken)</c>.</summary>
	/// <param name="driver">The driver.</param>
	/// <param name="context">The context, which may be <see langword="null"/> on purpose.</param>
	/// <param name="command">The command that enters the mode.</param>
	/// <param name="cancellationToken">The token.</param>
	/// <returns>A task that completes when the hook does.</returns>
	public static Task EnterConfigAsync(FortinetDriver driver, DriverContext? context, string? command, CancellationToken cancellationToken) =>
		InvokeAsync(driver, "EnterConfigAsync", [typeof(DriverContext), typeof(string), typeof(CancellationToken)], [context, command, cancellationToken]);

	/// <summary>Calls <c>LeaveConfigAfterFailureAsync(DriverContext, CancellationToken)</c>.</summary>
	/// <param name="driver">The driver.</param>
	/// <param name="context">The context, which may be <see langword="null"/> on purpose.</param>
	/// <param name="cancellationToken">The token.</param>
	/// <returns>A task that completes when the hook does.</returns>
	public static Task LeaveConfigAfterFailureAsync(FortinetDriver driver, DriverContext? context, CancellationToken cancellationToken) =>
		InvokeAsync(driver, "LeaveConfigAfterFailureAsync", [typeof(DriverContext), typeof(CancellationToken)], [context, cancellationToken]);

	/// <summary>Calls <c>RetainedLineCountAfterRejection(RejectedSend)</c>.</summary>
	/// <param name="driver">The driver.</param>
	/// <param name="rejected">The record of the rejected send, which may be <see langword="null"/> on purpose.</param>
	/// <returns>The count the driver gives, or <see langword="null"/> when it does not know.</returns>
	public static int? RetainedLineCountAfterRejection(FortinetDriver driver, RejectedSend? rejected)
	{
		MethodInfo hook = HookOf("RetainedLineCountAfterRejection", [typeof(RejectedSend)]);
		try
		{
			return (int?)hook.Invoke(driver, [rejected]);
		}
		catch (TargetInvocationException failure) when (failure.InnerException is not null)
		{
			ExceptionDispatchInfo.Capture(failure.InnerException).Throw();
			throw;
		}
	}

	private static Task InvokeAsync(FortinetDriver driver, string name, Type[] parameters, object?[] arguments)
	{
		MethodInfo hook = HookOf(name, parameters);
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

	private static MethodInfo HookOf(string name, Type[] parameters) =>
		typeof(FortinetDriver).GetMethod(name, HOOK, binder: null, types: parameters, modifiers: null)
			?? throw new InvalidOperationException($"The driver declares no hook '{name}' with these parameters.");
}
