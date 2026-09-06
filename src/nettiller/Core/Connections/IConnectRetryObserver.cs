// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tells the observer of a connect step that an attempt failed and will be repeated after a wait.
/// </summary>
/// <remarks>
/// <para>
/// The client creates the observer of a connect step through <see cref="IConnectRetryPolicy.CreateObserver"/>, only when the policy allows more than one attempt, and calls it from the loop that repeats the step. An
/// observer records; it neither decides nor waits, and it runs inside the connect step of a call. The client guards it: an exception that <see cref="Retrying"/> throws is swallowed, so the observer never
/// fails the connect or replaces the failure of an attempt. The one exception is a cancellation thrown while the token of the call is cancelled, which is the cancellation of the caller and ends the step; a cancellation or a timeout of
/// the observer itself while the token is not cancelled is swallowed like any other failure.
/// </para>
/// </remarks>
public interface IConnectRetryObserver
{
	/// <summary>Called after a failed attempt that will be repeated, before the wait.</summary>
	/// <param name="retry">What is known about the failure and the wait.</param>
	/// <remarks>An exception that this method throws is swallowed by the client, unless it is a cancellation thrown while the token of the call is cancelled.</remarks>
	void Retrying(ConnectRetry retry);
}
