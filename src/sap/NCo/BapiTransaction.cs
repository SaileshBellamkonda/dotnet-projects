// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Diagnostics;
using GoldBull.Sap.NCo.Exceptions;

namespace GoldBull.Sap.NCo;

/// <summary>
/// One SAP logical unit of work: BAPIs that are called in one stateful session and then committed or rolled back together.
/// </summary>
/// <remarks>
/// <para>
/// A commit that runs outside the session of the BAPIs saves nothing, without an error. This type keeps the session open from
/// <see cref="BapiExtensions.BeginBapiTransaction"/> until it is disposed. NCo ties the session to the calling thread, so use and dispose the transaction on the thread that
/// started it, without an <see langword="await"/> in between.
/// </para>
/// </remarks>
public sealed class BapiTransaction : IDisposable
{
	private readonly RfcDestination _destination;
	private bool _completed;
	private bool _failed;
	private bool _disposed;

	/// <summary>Starts the stateful session.</summary>
	/// <param name="destination">The RFC destination.</param>
	internal BapiTransaction(RfcDestination destination)
	{
		_destination = destination;
		RfcSessionManager.BeginContext(destination);
	}

	/// <summary>
	/// Calls a BAPI in the transaction and checks its messages.
	/// </summary>
	/// <param name="function">The BAPI, with its parameters set.</param>
	/// <param name="returnParameter">The parameter that holds the messages, or <see langword="null"/> for a function that has none.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="function"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown, before the call, when the function has no parameter named <paramref name="returnParameter"/>.</exception>
	/// <exception cref="BapiException">Thrown when the BAPI returned an error or abort message.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the transaction was committed or rolled back.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the transaction is disposed.</exception>
	/// <exception cref="RfcBaseException">Thrown when the call fails.</exception>
	/// <remarks>
	/// <para>After a failed call the transaction can only be rolled back.</para>
	/// </remarks>
	public void Invoke(IRfcFunction function, string? returnParameter = BapiExtensions.RETURN_PARAMETER)
	{
		ArgumentNullException.ThrowIfNull(function);
		ThrowIfNotOpen();
		if (returnParameter is not null)
		{
			BapiExtensions.GetReturnParameter(function, returnParameter);
		}

		bool succeeded = false;
		try
		{
			SapNcoTelemetry.Invoke(function, _destination);
			if (returnParameter is not null)
			{
				function.ThrowIfBapiError(returnParameter);
			}

			succeeded = true;
		}
		finally
		{
			_failed |= !succeeded;
		}
	}

	/// <summary>
	/// Saves the work of the transaction with <c>BAPI_TRANSACTION_COMMIT</c>.
	/// </summary>
	/// <param name="wait">Whether to wait until the database is updated, so that later reads see the changes.</param>
	/// <exception cref="BapiException">Thrown when the commit returned an error.</exception>
	/// <exception cref="InvalidOperationException">Thrown when a call failed, or the transaction was committed or rolled back.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the transaction is disposed.</exception>
	/// <exception cref="RfcBaseException">Thrown when the call fails; whether SAP saved the work is then unknown.</exception>
	public void Commit(bool wait = true)
	{
		ThrowIfNotOpen();
		if (_failed)
		{
			throw new InvalidOperationException("A call of this transaction failed, so it can only be rolled back.");
		}

		IRfcFunction commit = _destination.Repository.CreateFunction("BAPI_TRANSACTION_COMMIT");
		commit.SetValue("WAIT", wait ? "X" : " ");
		SapNcoTelemetry.Invoke(commit, _destination);
		commit.ThrowIfBapiError();
		_completed = true;
	}

	/// <summary>
	/// Discards the work of the transaction with <c>BAPI_TRANSACTION_ROLLBACK</c>.
	/// </summary>
	/// <exception cref="InvalidOperationException">Thrown when the transaction was committed or rolled back.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the transaction is disposed.</exception>
	/// <exception cref="RfcBaseException">Thrown when the call fails.</exception>
	public void Rollback()
	{
		ThrowIfNotOpen();
		SapNcoTelemetry.Invoke(_destination.Repository.CreateFunction("BAPI_TRANSACTION_ROLLBACK"), _destination);
		_completed = true;
	}

	/// <summary>
	/// Rolls back a transaction that was not completed, and ends the stateful session.
	/// </summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		try
		{
			if (!_completed)
			{
				Rollback();
			}
		}
		catch (RfcBaseException)
		{
			// The session ends below, and SAP discards work that was not committed with it. Throwing here would hide the first failure.
		}
		finally
		{
			_disposed = true;
			RfcSessionManager.EndContext(_destination);
		}
	}

	/// <summary>Throws when no more calls are possible.</summary>
	private void ThrowIfNotOpen()
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_completed)
		{
			throw new InvalidOperationException("The transaction was already committed or rolled back.");
		}
	}
}
