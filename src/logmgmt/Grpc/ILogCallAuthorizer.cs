// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Decides, once per call, whether the caller of the gRPC log service is accepted and which application it may write for.
/// </summary>
/// <remarks>
/// <para>
/// The seam is used by <see cref="LogCallAuthorizationInterceptor"/>. A host implements it over its own means (an API key header, a client certificate, a bearer token) and registers it with
/// <see cref="LogMgmtGrpcServiceCollectionExtensions"/>. The implementation is a singleton and must be safe for concurrent calls.
/// </para>
/// <para>
/// A host that wants no authorization registers no authorizer; <see cref="GrpcLogApi"/> then accepts every caller and trusts the application id of each entry.
/// With an authorizer registered and no interceptor, the service refuses every call.
/// </para>
/// </remarks>
/// <seealso cref="LogCallIdentity"/>
/// <seealso cref="LogCallAuthorizationInterceptor"/>
public interface ILogCallAuthorizer
{
	/// <summary>
	/// Authorizes the caller of one call.
	/// </summary>
	/// <param name="context">The <see cref="ServerCallContext"/> of the call, with its request headers, peer and authentication context.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the identity of the caller, or <see langword="null"/> when the caller is refused, which ends the call with <see cref="StatusCode.Unauthenticated"/>.
	/// </returns>
	/// <remarks>
	/// This method is asynchronous; the cancellation of the call is observed through <see cref="ServerCallContext.CancellationToken"/> of <paramref name="context"/>.
	/// </remarks>
	ValueTask<LogCallIdentity?> AuthorizeAsync(ServerCallContext context);
}
