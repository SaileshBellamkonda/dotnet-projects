// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Diagnostics;

namespace GoldBull.Sap.NCo;

public static partial class RfcDestinationExtensions
{
	/// <summary>
	/// Calls a function module with its parameters taken from an object, and returns its results as a <typeparamref name="TResponse"/>.
	/// </summary>
	/// <typeparam name="TResponse">The type whose writable properties take the results.</typeparam>
	/// <param name="destination">The RFC destination.</param>
	/// <param name="functionName">The name of the function module.</param>
	/// <param name="request">The parameters to set, or <see langword="null"/> to set none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before the call; it does not interrupt a call in progress.</param>
	/// <returns>The results of the call.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="functionName"/> is <see langword="null"/> or white space.</exception>
	/// <exception cref="InvalidOperationException">Thrown when a result cannot be converted to the type of its property.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
	/// <exception cref="RfcBaseException">Thrown when the parameters do not fit the function module, or the call fails.</exception>
	/// <remarks>
	/// <para>
	/// The function is called once, because not every function module is safe to run twice. For retries, use <see cref="IRfcFunction"/> with
	/// <see cref="RfcDataContainerExtensions.SetValues"/>, <see cref="RfcFunctionExtensions.InvokeWithRetry"/> and <see cref="RfcDataContainerExtensions.GetValues{T}"/>.
	/// </para>
	/// </remarks>
	public static TResponse Invoke<TResponse>(this RfcDestination destination, string functionName, object? request = null, CancellationToken cancellationToken = default)
		where TResponse : new()
	{
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
		cancellationToken.ThrowIfCancellationRequested();

		IRfcFunction function = destination.Repository.CreateFunction(functionName);
		if (request is not null)
		{
			function.SetValues(request);
		}

		SapNcoTelemetry.Invoke(function, destination);
		return function.GetValues<TResponse>();
	}
}
