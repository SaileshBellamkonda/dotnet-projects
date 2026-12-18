// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.LogMgmt;

/// <summary>
/// Provides extension methods for registering the authorization seam and the options of the gRPC log service.
/// </summary>
/// <remarks>
/// <para>
/// The helpers register services only. The interceptor is added to the gRPC pipeline by the host, because <c>AddGrpc</c> and <c>GrpcServiceOptions</c> belong to the <c>Grpc.AspNetCore.Server</c> package,
/// which this project does not reference:
/// </para>
/// <para>
/// A host that wants no authorization does not add the interceptor; <see cref="GrpcLogApi"/> then accepts every caller and logs one warning for the first call, unless
/// <see cref="GrpcLogApiOptions.AllowAnonymous"/> is <see langword="true"/>. A host that registers an authorizer and forgets the interceptor has every call refused.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddLogCallAuthorization&lt;ApiKeyAuthorizer&gt;();
/// services.AddGrpc(options =&gt; options.Interceptors.Add&lt;LogCallAuthorizationInterceptor&gt;());
/// </code>
/// </example>
/// <seealso cref="ILogCallAuthorizer"/>
/// <seealso cref="LogCallAuthorizationInterceptor"/>
/// <seealso cref="GrpcLogApiOptions"/>
public static class LogMgmtGrpcServiceCollectionExtensions
{
	/// <summary>
	/// Registers an authorizer for the calls of the log service, the interceptor that runs it, and the options of the service bound from the <c>LogMgmt:Grpc</c> section of the configuration.
	/// </summary>
	/// <typeparam name="TAuthorizer">The implementation of <see cref="ILogCallAuthorizer"/>; it is registered as a singleton.</typeparam>
	/// <param name="services">The <see cref="IServiceCollection"/> to register services into.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The host adds the interceptor to the gRPC pipeline itself:
	/// <c>services.AddGrpc(options =&gt; options.Interceptors.Add&lt;LogCallAuthorizationInterceptor&gt;())</c>.
	/// </remarks>
	public static IServiceCollection AddLogCallAuthorization<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TAuthorizer>(this IServiceCollection services)
		where TAuthorizer : class, ILogCallAuthorizer
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddSingleton<ILogCallAuthorizer, TAuthorizer>();
		services.AddSingleton<LogCallAuthorizationInterceptor>();
		_ = services.AddOptions<GrpcLogApiOptions>().BindConfiguration(GrpcLogApiOptions.SECTION_NAME);

		return services;
	}

	/// <summary>
	/// Configures the bounds, the timestamp window and the anonymous-caller setting of the gRPC log service in code.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to register the configuration into.</param>
	/// <param name="configure">The action that sets the <see cref="GrpcLogApiOptions"/>.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddGrpcLogApiOptions(this IServiceCollection services, Action<GrpcLogApiOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configure);

		_ = services.Configure(configure);

		return services;
	}
}
