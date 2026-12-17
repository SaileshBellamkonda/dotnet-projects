// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Grpc.Core.Interceptors;

namespace GoldBull.LogMgmt;

/// <summary>
/// A server interceptor that asks an <see cref="ILogCallAuthorizer"/> to authorize each call of the log service before the service runs.
/// </summary>
/// <param name="authorizer">The authorizer that decides per call. Must not be <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// The <c>Log</c> contract has a unary method (<c>Write</c>) and a client-streaming method (<c>Stream</c>); both are authorized once per call, never per streamed entry. The other kinds of method are not
/// part of the contract and pass through unchanged. A refused caller gets <see cref="StatusCode.Unauthenticated"/> and the service is not called.
/// </para>
/// <para>
/// Add it to the gRPC host with <c>services.AddGrpc(options =&gt; options.Interceptors.Add&lt;LogCallAuthorizationInterceptor&gt;())</c>.
/// </para>
/// </remarks>
/// <exception cref="ArgumentNullException">Thrown when <paramref name="authorizer"/> is <see langword="null"/>.</exception>
/// <seealso cref="ILogCallAuthorizer"/>
public sealed class LogCallAuthorizationInterceptor(ILogCallAuthorizer authorizer) : Interceptor
{
	private readonly ILogCallAuthorizer _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));

	/// <inheritdoc/>
	/// <exception cref="RpcException">Thrown with <see cref="StatusCode.Unauthenticated"/> when the authorizer refuses the caller.</exception>
	public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
		TRequest request,
		ServerCallContext context,
		UnaryServerMethod<TRequest, TResponse> continuation)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(continuation);

		await AuthorizeAsync(context).ConfigureAwait(false);
		return await continuation(request, context).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="RpcException">Thrown with <see cref="StatusCode.Unauthenticated"/> when the authorizer refuses the caller.</exception>
	public override async Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(
		IAsyncStreamReader<TRequest> requestStream,
		ServerCallContext context,
		ClientStreamingServerMethod<TRequest, TResponse> continuation)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(continuation);

		await AuthorizeAsync(context).ConfigureAwait(false);
		return await continuation(requestStream, context).ConfigureAwait(false);
	}

	/// <summary>
	/// Asks the authorizer and stores the identity it returns in the user state of the call.
	/// </summary>
	/// <param name="context">The context of the call.</param>
	/// <returns>A <see cref="Task"/> that completes when the caller is accepted.</returns>
	/// <exception cref="RpcException">Thrown with <see cref="StatusCode.Unauthenticated"/> when the authorizer returns <see langword="null"/>.</exception>
	/// <remarks>This method is asynchronous; the authorizer observes the cancellation of the call through <paramref name="context"/>.</remarks>
	private async Task AuthorizeAsync(ServerCallContext context)
	{
		LogCallIdentity? identity = await _authorizer.AuthorizeAsync(context).ConfigureAwait(false);
		if (identity is null)
		{
			throw new RpcException(new Status(StatusCode.Unauthenticated, "The caller is not authorized to write log entries."));
		}

		context.UserState[LogCallIdentity.UserStateKey] = identity;
	}
}
